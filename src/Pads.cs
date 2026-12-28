// Controllers. Three ways to read them, all built into Windows:
//   XInput        Xbox pads and everything that pretends to be one (8BitDo, GameSir, Steam Input...)
//   direct HID    Sony DualSense, DualSense Edge, DualShock 4: also gives the battery level
//   winmm         any other pad or stick: layouts of known ones are in pads.txt, buttons can be reassigned in the settings
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace YakL {

enum Act { None, Left, Right, Up, Down, Ok, Back, Menu, Search, PrevTab, NextTab, PageUp, PageDown, Settings }

// Buttons by place, not by letter: South is A on Xbox, Cross on PlayStation, B on Nintendo
[Flags] enum Btn {
  None = 0, South = 1, East = 2, West = 4, North = 8, LB = 16, RB = 32, LT = 64, RT = 128, Select = 256, Start = 512, L3 = 1024,
      R3 = 2048, Guide = 4096, Up = 8192, Down = 16384, Left = 32768, Right = 65536, Mic = 131072
}

struct PadState { public Btn B; public float LX, LY, RX, RY; }

// Wheels and flight sticks: pedals and throttles rest at the end of their way, switches stay pressed. Such an axis is no
// stick: it counts only after a second in the middle. A button that was pressed from the start counts after it was released
class Rest {
  bool seen; Btn stuck; readonly bool[] pedal = new bool[4]; readonly DateTime[] mid = new DateTime[4];
  public PadState Clean(PadState s, DateTime now) {
    var v = new[] { s.LX, s.LY, s.RX, s.RY };
    if (!seen) { seen = true; stuck = s.B; for (int k = 0; k < 4; k++) pedal[k] = Math.Abs(v[k]) > .6f; }
    stuck &= s.B;
    s.B &= ~stuck;
    for (int k = 0; k < 4; k++) {
      if (!pedal[k]) continue;
      if (Math.Abs(v[k]) > .25f) mid[k] = DateTime.MinValue;
      else if (mid[k] == DateTime.MinValue) mid[k] = now;
      else if ((now - mid[k]).TotalSeconds >= 1) pedal[k] = false;
      if (pedal[k]) v[k] = 0;
    }
    s.LX = v[0]; s.LY = v[1]; s.RX = v[2]; s.RY = v[3];
    return s;
  }
}

class PadInfo { public string Key, Name, Kind; public int Battery = -1; public bool Charging, Approx, Mic; }

static class Pads {
  // ---------- XInput ----------
  [StructLayout(LayoutKind.Sequential)] struct XState {
    public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; public uint Spare;
  }
  [StructLayout(LayoutKind.Sequential)] struct XRumble { public ushort Low, High; }
  [StructLayout(LayoutKind.Sequential)] struct XPower { public byte Type, Level; }
  [DllImport("hid.dll")] static extern bool HidD_SetNumInputBuffers(Microsoft.Win32.SafeHandles.SafeFileHandle h, int n);
  public static volatile bool Idle;      // nobody looks at the launcher: read rarely
  [DllImport("xinput1_4.dll")] static extern int XInputGetState(int i, out XState s);
  // The same call without a public name: it also tells about the big Xbox button
  [DllImport("xinput1_4.dll", EntryPoint = "#100")] static extern int XInputGetStateEx(int i, out XState s);
  [DllImport("xinput1_4.dll")] static extern int XInputSetState(int i, ref XRumble r);
  [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int i, byte type, out XPower p);
  static readonly bool[] xOn = new bool[4];
  static DateTime xLook = DateTime.MinValue, xPower = DateTime.MinValue;
  static readonly XPower[] power = new XPower[4];
  static bool noX;
  public static PadState FromX(ushort b, byte lt, byte rt, short lx, short ly, short rx, short ry) {
    Btn r = 0;
    var map = new[] {
      Btn.Up, Btn.Down, Btn.Left, Btn.Right, Btn.Start, Btn.Select, Btn.L3, Btn.R3, Btn.LB, Btn.RB, Btn.None, Btn.None, Btn.South,
      Btn.East, Btn.West, Btn.North
    };
    for (int k = 0; k < 16; k++) if ((b >> k & 1) != 0) r |= map[k]; if (lt > 60) r |= Btn.LT; if (rt > 60) r |= Btn.RT;
    return new PadState { B = r, LX = lx / 32767f, LY = -ly / 32767f, RX = rx / 32767f, RY = -ry / 32767f };
  }

  // ---------- Sony over HID ----------
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string f,
      uint access, int share, IntPtr sec, int mode, int flags, IntPtr t);
  [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out int len,
      ref Guid g, string dev, int flags);
  [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid g, string dev,
      char[] buf, int len, int flags);
  public static List<string> HidPaths() { return Interfaces(new Guid("4D1E55B2-F16F-11CF-88CB-001111000030")); }
  public static List<string> Interfaces(Guid g) {
    int n;
    if (CM_Get_Device_Interface_List_SizeW(out n, ref g, null, 0) != 0 || n < 2) return new List<string>();
    var b = new char[n];
    return CM_Get_Device_Interface_ListW(ref g, null, b, n, 0) != 0 ? new List<string>() : new string(b)
        .Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries).ToList();
  }
  // null: not a Sony pad. Both address styles: usb "vid_054c&pid_0ce6", bluetooth "vid&0002054c_pid&0ce6"
  public static string SonyModel(string path) {
    string p = path.ToLowerInvariant();
    if (!p.Contains("vid_054c") && !p.Contains("vid&0002054c")) return null;
    if (p.Contains("&mi_") && !p.Contains("&mi_03")) return null;
    Func<string, bool> pid = x => p.Contains("pid_" + x) || p.Contains("pid&" + x);
    return pid("0ce6") ? "DualSense" : pid("0df2") ? "DualSense Edge" : pid("05c4") || pid("09cc") || pid("0ba0") ? "DualShock 4"
        : null;
  }
  class Sony {
    public string Path, Model;
    public PadState State;
    public int Battery = -1;
    public bool Charging, Dead, Mic;
    public DateTime Seen;
    public readonly object Gate = new object();
  }
  static readonly List<Sony> sony = new List<Sony>(); static Thread watcher; static volatile bool stop;
  // Reads one report. False: this report carries no buttons
  public static bool FromSony(byte[] r, int n, bool ds4, out PadState s, ref int battery, ref bool charging) {
    s = new PadState(); int at, btn;
    if (ds4) {
      if (r[0] == 0x11 && n >= 33) { at = 3; btn = 7; } else if (r[0] == 0x01 && n >= 10) { at = 1; btn = 5; } else return false;
      int p = r[0] == 0x11 ? 32 : n >= 64 ? 30 : -1;
      if (p > 0) { charging = (r[p] & 16) != 0; battery = Math.Min(100, (r[p] & 15) * 10); }
    }
    else {
      if (r[0] == 0x31 && n >= 55) { at = 2; btn = 9; } else if (r[0] == 0x01
          && n >= 64) { at = 1; btn = 8; } else if (r[0] == 0x01 && n >= 10) { at = 1; btn = 5; } else return false;
      int p = r[0] == 0x31 ? 54 : n >= 64 ? 53 : -1;
      if (p > 0) {
        int st = r[p] >> 4; if (st <= 2) { charging = st == 1; battery = st == 2 ? 100 : Math.Min(100, (r[p] & 15) * 10 + 5); }
      }
    }
    Func<int, float> ax = k => (r[k] - 127.5f) / 127.5f;
    s.LX = ax(at);
    s.LY = ax(at + 1);
    s.RX = ax(at + 2);
    s.RY = ax(at + 3);
    int a = r[btn], b = r[btn + 1], c = r[btn + 2], hat = a & 15;
    s.B = Hat(hat < 8 ? hat * 4500 : -1);
    var m1 = new[] { Btn.West, Btn.South, Btn.East, Btn.North };
    for (int k = 0; k < 4; k++) if ((a >> 4 + k & 1) != 0) s.B |= m1[k];
    var m2 = new[] { Btn.LB, Btn.RB, Btn.LT, Btn.RT, Btn.Select, Btn.Start, Btn.L3, Btn.R3 };
    for (int k = 0; k < 8; k++) if ((b >> k & 1) != 0) s.B |= m2[k];
    if ((c & 1) != 0) s.B |= Btn.Guide;
    if ((c & 2) != 0) s.B |= Btn.Select;
    if (HasMic(r, n, ds4) && (c & 4) != 0) s.B |= Btn.Mic;
    return true;
  }
  // The button under the PS button. In a short report the same place is a counter
  public static bool HasMic(byte[] r, int n, bool ds4) { return !ds4 && (r[0] == 0x31 && n >= 55 || r[0] == 1 && n >= 64); }
  // Angle in hundredths of a degree, -1: not pressed
  public static Btn Hat(int pov) {
    if (pov < 0 || pov >= 36000) return Btn.None;
    Btn r = 0;
    if (pov > 29000 || pov < 7000) r |= Btn.Up;
    if (pov > 2000 && pov < 16000) r |= Btn.Right;
    if (pov > 11000 && pov < 25000) r |= Btn.Down;
    if (pov > 20000 && pov < 34000) r |= Btn.Left;
    return r;
  }
  static void Listen(Sony d) {
    new Thread(() => {
      try {
        using (var h = CreateFileW(d.Path, 0x80000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) {
          if (h.IsInvalid) { d.Dead = true; return; }
          // By cable a pad sends up to 1000 reports a second. Only the two newest are kept, and about 60 a second are read
          HidD_SetNumInputBuffers(h, 2);
          using (var f = new FileStream(h, FileAccess.Read, 1)) {
            var b = new byte[547];
            while (!stop) {
              Thread.Sleep(!Idle ? 8 : Knob.On ? 30 : 250);
              int n = f.Read(b, 0, b.Length);
              if (n <= 0) break;
              PadState s;
              int bat = d.Battery;
              bool ch = d.Charging;
              if (FromSony(b, n, d.Model == "DualShock 4", out s, ref bat, ref ch))
                lock (d.Gate) {
                  d.State = s; d.Battery = bat; d.Charging = ch; d.Seen = DateTime.UtcNow;
                  d.Mic = HasMic(b, n, d.Model == "DualShock 4");
                }
            }
          }
        }
      } catch { }
      d.Dead = true;
    }) { IsBackground = true, Name = "sony pad" }.Start();
  }

  // ---------- any other pad ----------
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct JoyCaps {
    public ushort Mid, Pid;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
    public uint XMin, XMax, YMin, YMax, ZMin, ZMax, NumButtons, PerMin, PerMax, RMin, RMax, UMin, UMax, VMin, VMax, Caps, MaxAxes,
        NumAxes, MaxButtons;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string RegKey;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string OemVxD;
  }
  [StructLayout(LayoutKind.Sequential)] struct JoyInfo {
    public int Size, Flags, X, Y, Z, R, U, V; public uint Buttons; public int ButtonNumber, Pov, Res1, Res2;
  }
  [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern int joyGetDevCapsW(IntPtr id, out JoyCaps c, int size);
  [DllImport("winmm.dll")] static extern int joyGetPosEx(int id, ref JoyInfo i);
  [DllImport("winmm.dll")] static extern int joyConfigChanged(int flags);
  class Joy { public int Id; public JoyCaps Caps; public string Key; public Rest Rest; }
  static int hidCount = -1;
  static volatile List<Joy> joys = new List<Joy>();
  static readonly object joyGate = new object();
  static volatile uint rawButtons;
  static volatile string rawKey = "";
  public static readonly Btn[] Assignable = {
    Btn.South, Btn.East, Btn.West, Btn.North, Btn.LB, Btn.RB, Btn.LT, Btn.RT, Btn.Select, Btn.Start
  };
  // Nintendo counts its buttons differently; most others follow the old DirectInput order
  public static Dictionary<Btn, int> DefaultMap(bool nintendo) {
    var order = nintendo ? new[] {
      Btn.South, Btn.East, Btn.West, Btn.North, Btn.LB, Btn.RB, Btn.LT, Btn.RT, Btn.Select, Btn.Start
    } : new[] { Btn.West, Btn.South, Btn.East, Btn.North, Btn.LB, Btn.RB, Btn.LT, Btn.RT, Btn.Select, Btn.Start };
    return order.Select((b, k) => new { b, k }).ToDictionary(x => x.b, x => x.k);
  }
  // The order of buttons in pads.txt
  static readonly Btn[] Order = {
    Btn.South, Btn.East, Btn.West, Btn.North, Btn.LB, Btn.RB, Btn.LT, Btn.RT, Btn.Select, Btn.Start, Btn.L3, Btn.R3, Btn.Guide,
    Btn.Up, Btn.Down, Btn.Left, Btn.Right
  };
  static Dictionary<string, string> models;
  static string Model(string key) {
    if (models == null) {
      var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
      using (var r = new StreamReader(typeof(Pads).Assembly.GetManifestResourceStream("pads.txt"), Encoding.UTF8))
        for (string s = r.ReadLine(); s != null; s = r.ReadLine())
          if (s.Length > 10 + Order.Length && s[0] != '#') d[s.Substring(0, 8)] = s.Substring(9);
      models = d;
    }
    string line;
    return models.TryGetValue(key, out line) ? line : null;
  }
  public static string ModelName(string key) {
    string s = Model(key);
    return s == null ? "" : s.Substring(Order.Length + 1);
  }
  // Which pictures of buttons suit it
  public static string KindOf(string key) {
    string n = ModelName(key);
    if (key.StartsWith("057e") || Regex.IsMatch(n, @"\b(Nintendo|Switch|S?NES|N64|GameCube|Joy-?Con|Famicom)\b",
        Rx.Any)) return "nintendo";
    return key.StartsWith("054c") || Regex.IsMatch(n, @"\b(PS[1-5]|PSX|PlayStation|DualShock|DualSense)\b", Rx.Any)
        ? "ps" : "generic";
  }
  static Dictionary<Btn, int> Known_(string key) {
    string s = Model(key);
    if (s == null) return DefaultMap(key.StartsWith("057e"));
    var m = new Dictionary<Btn, int>();
    for (int k = 0; k < Order.Length; k++) {
      int n = "0123456789abcdefghijklmnopqrstuv".IndexOf(s[k]);
      if (n >= 0) m[Order[k]] = n;
    }
    return m;
  }
  static readonly Dictionary<string, Dictionary<Btn, int>> maps = new Dictionary<string, Dictionary<Btn, int>>();
  static object mapsOf;
  public static Dictionary<Btn, int> MapOf(string key) {
    object all = Settings.Get("padMaps");
    lock (maps) {
      if (all != mapsOf) { maps.Clear(); mapsOf = all; }
      Dictionary<Btn, int> m;
      if (maps.TryGetValue(key, out m)) return m;
      m = Known_(key);
      var own = J.Get(all, key) as Dictionary<string, object>;
      var mine = new Dictionary<Btn, int>();
      if (own != null)
        foreach (var x in own) {
          Btn b;
          int n;
          if (Enum.TryParse(x.Key, out b) && int.TryParse(Convert.ToString(x.Value), out n) && n >= 0 && n < 32) mine[b] = n;
        }
      // One button does one thing: what the user has chosen replaces what it did before
      foreach (var b in m.Keys.Where(b => mine.ContainsValue(m[b])).ToList()) m.Remove(b);
      foreach (var x in mine) m[x.Key] = x.Value;
      return maps[key] = m;
    }
  }
  public static void SaveMap(string key, Dictionary<Btn, int> map) {
    var all = new Dictionary<string, object>(Settings.Get("padMaps") as Dictionary<string, object> ?? new Dictionary<string,
        object>());
    if (map == null) all.Remove(key);
    else all[key] = map.ToDictionary(x => x.Key.ToString(), x => (object)x.Value);
    Settings.Set("padMaps", all);
  }
  public static Btn FromRaw(uint raw, Dictionary<Btn, int> map) {
    Btn r = 0; foreach (var x in map) if ((raw >> x.Value & 1) != 0) r |= x.Key; return r;
  }
  static float Axis(int v, uint min, uint max) {
    return max <= min ? 0 : Math.Max(-1, Math.Min(1, (float)((v - (double)min) / (max - (double)min) * 2 - 1)));
  }

  // ---------- together ----------
  public static event Action<PadInfo, bool> Plugged;      // raised on a background thread
  public static event Action Called;                      // the big button was held down
  static int held;
  static void Big() {
    if (!Settings.Bool("padWake")) { held = 0; return; }
    bool down = false;
    lock (sony)
      foreach (var d in sony)
        lock (d.Gate) down |= (d.State.B & Btn.Guide) != 0 && (DateTime.UtcNow - d.Seen).TotalSeconds < 1;
    if (!noX && !AsXbox.On)
      try {
        for (int k = 0; k < 4; k++) { XState s; if (xOn[k] && XInputGetStateEx(k, out s) == 0) down |= (s.Buttons & 0x400) != 0; }
      } catch (EntryPointNotFoundException) { }
    held = down ? held + 1 : 0;
    var c = Called;
    if (held == 6 && c != null) c();
  }
  static volatile List<PadInfo> list = new List<PadInfo>();
  public static List<PadInfo> List { get { return list; } }
  static string lastKey = "";
  public static PadInfo Current { get { var l = list; return l.FirstOrDefault(x => x.Key == lastKey) ?? l.FirstOrDefault(); } }
  public static string RawKey { get { return rawKey; } } public static uint RawButtons { get { return rawButtons; } }
  // Which button pictures to show
  public static string Glyphs {
    get {
      string s = Settings.Str("padGlyphs");
      if (s != "auto") return s;
      var c = Current;
      return c == null || c.Kind == "generic" ? "xbox" : c.Kind;
    }
  }

  public static void Begin() {
    if (watcher != null) return; stop = false; watcher = new Thread(Look) { IsBackground = true, Name = "pads" }; watcher.Start();
  }
  public static void End() { stop = true; }
  // Every two seconds: what is connected now
  static void Look() {
    bool first = true;
    while (!stop) {
      try {
        var now = new List<PadInfo>(); var paths = HidPaths().Where(p => SonyModel(p) != null).ToList();
        lock (sony) {
          sony.RemoveAll(d => d.Dead || !paths.Contains(d.Path));
          foreach (string p in paths)
            if (sony.All(d => d.Path != p)) { var d = new Sony { Path = p, Model = SonyModel(p) }; sony.Add(d); Listen(d); }
          foreach (var d in sony)
            now.Add(new PadInfo { Key = d.Path, Name = d.Model, Kind = "ps", Battery = d.Battery, Charging = d.Charging, Mic = d.Mic });
        }
        int xs = 0;
        // The pretended controller for a game is the real one for the second time
        if (!noX && AsXbox.On) for (int k = 0; k < 4; k++) xOn[k] = false;
        else if (!noX)
          try {
            for (int k = 0; k < 4; k++) {
              XState s;
              bool on = XInputGetState(k, out s) == 0;
              xOn[k] = on;
              if (!on) continue;
              xs++;
              XPower p;
              var i = new PadInfo { Key = "x" + k, Name = "Xbox controller" + (k > 0 ? " " + (k + 1) : ""), Kind = "xbox" };
              if (XInputGetBatteryInformation(k, 0, out p) == 0 && (p.Type == 2 || p.Type == 3)) {
                i.Battery = new[] { 5, 30, 65, 100 }[Math.Min((int)p.Level, 3)]; i.Approx = true;
              }
              now.Add(i);
            }
          } catch (DllNotFoundException) { noX = true; }
        int hids = HidPaths().Count; if (hids != hidCount) { hidCount = hids; joyConfigChanged(0); } var js = new List<Joy>();
        for (int k = 0; k < 16; k++) {
          var q = new JoyInfo { Size = Marshal.SizeOf(typeof(JoyInfo)), Flags = 255 };
          if (joyGetPosEx(k, ref q) != 0) continue;
          JoyCaps c;
          if (joyGetDevCapsW((IntPtr)k, out c, Marshal.SizeOf(typeof(JoyCaps))) != 0) continue;
          // already read above: winmm lists Xbox pads as well
          if (c.Mid == 0x054C && paths.Count > 0) continue; if ((xs > 0 || AsXbox.On) && c.Mid != 0x057E) continue;
          string key = c.Mid.ToString("x4") + c.Pid.ToString("x4");
          var same = joys.FirstOrDefault(x => x.Id == k && x.Key == key);
          js.Add(new Joy { Id = k, Caps = c, Key = key, Rest = same == null ? new Rest() : same.Rest });
          now.Add(new PadInfo { Key = key, Name = OemName(c, key), Kind = KindOf(key) });
        }
        joys = js; var was = list; list = now; var e = Plugged;
        if (e != null && !first) {
          foreach (var x in now) if (was.All(y => y.Key != x.Key)) e(x, true);
          foreach (var x in was) if (now.All(y => y.Key != x.Key)) e(x, false);
        }
        first = false;
      } catch (Exception e) { Log.Error("pads", e); }
      for (int k = 0; k < (Idle ? 60 : 20) && !stop; k++) {
        Thread.Sleep(100);
        try { Big(); } catch (Exception e) { Log.Error("big button", e); }
      }
    }
  }
  static string OemName(JoyCaps c, string key) {
    if (ModelName(key) != "") return ModelName(key);
    string n = Reg.Get(@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_"
        + c.Mid.ToString("X4") + "&PID_" + c.Pid.ToString("X4"), "OEMName");
    return n != "" ? n.Trim() : c.Mid == 0x057E ? "Nintendo controller" : string.IsNullOrEmpty(c.Name)
        || c.Name.StartsWith("Microsoft PC-joystick") ? "Controller " + key : c.Name;
  }

  // All pads together: any of them can drive the launcher
  public static PadState Read() {
    var all = new PadState();
    Action<PadState, string> add = (s, key) => {
      if (s.B != 0 || Math.Abs(s.LX) > .5f || Math.Abs(s.LY) > .5f) lastKey = key;
      all.B |= s.B;
      if (Math.Abs(s.LX) > Math.Abs(all.LX)) all.LX = s.LX;
      if (Math.Abs(s.LY) > Math.Abs(all.LY)) all.LY = s.LY;
      if (Math.Abs(s.RX) > Math.Abs(all.RX)) all.RX = s.RX;
      if (Math.Abs(s.RY) > Math.Abs(all.RY)) all.RY = s.RY;
    };
    if (!noX)
      for (int k = 0; k < 4; k++)
        if (xOn[k]) {
          XState s; if (XInputGetState(k, out s) == 0) add(FromX(s.Buttons, s.LT, s.RT, s.LX, s.LY, s.RX, s.RY), "x" + k);
        }
    lock (sony) foreach (var d in sony) lock (d.Gate) if ((DateTime.UtcNow - d.Seen).TotalSeconds < 1) add(d.State, d.Path);
    // The window and the volume buttons may read at the same moment
    lock (joyGate) foreach (var j in joys) {
      var q = new JoyInfo { Size = Marshal.SizeOf(typeof(JoyInfo)), Flags = 255 };
      if (joyGetPosEx(j.Id, ref q) != 0) continue;
      rawKey = j.Key;
      rawButtons = q.Buttons;
      var c = j.Caps;
      add(j.Rest.Clean(new PadState {
        B = FromRaw(q.Buttons, MapOf(j.Key)) | Hat((q.Pov & 0xFFFF) == 0xFFFF ? -1 : q.Pov & 0xFFFF),
        LX = Axis(q.X, c.XMin, c.XMax), LY = Axis(q.Y, c.YMin, c.YMax), RX = Axis(q.Z, c.ZMin, c.ZMax),
        RY = Axis(q.R, c.RMin, c.RMax)
      }, DateTime.UtcNow), j.Key);
    }
    return all;
  }
  public static void Buzz() {
    if (!Settings.Bool("padRumble") || noX) return;
    for (int k = 0; k < 4; k++)
      if (xOn[k]) {
        int i = k;
        Work.Run("rumble", () => {
          var r = new XRumble { High = 9000 }; XInputSetState(i, ref r); Thread.Sleep(45); r.High = 0; XInputSetState(i, ref r);
        });
      }
  }
}

// Turns pad states into menu actions, with auto-repeat while a direction is held
class PadReader {
  // Armed = false: what is pressed at the next look was pressed elsewhere and does nothing here until it is released
  Btn was, old; Act held, stuck; DateTime next; int count; public bool Armed;
  bool down; DateTime since, last;
  // Steam can turn the buttons of a controller into keys and mouse clicks on the desktop. True while a button is pressed
  // and a moment after: whatever comes from the keyboard now is the same press for the second time.
  // Not longer than ten seconds: a stuck switch of a joystick must not lock the keyboard
  public bool Echo(PadState s, DateTime now, float dead) {
    if (!Armed) return false;
    Act d = Direction(s, dead);
    if ((s.B & ~old) != 0 || d != Act.None && d != stuck) {
      if (!down) { down = true; since = now; }
      last = now;
      return (now - since).TotalSeconds < 10;
    }
    bool just = (now - last).TotalMilliseconds < 150 && (last - since).TotalSeconds < 10;
    down = false;
    return just;
  }
  public static Act Direction(PadState s, float dead) {
    if ((s.B & Btn.Left) != 0) return Act.Left;
    if ((s.B & Btn.Right) != 0) return Act.Right;
    if ((s.B & Btn.Up) != 0) return Act.Up;
    if ((s.B & Btn.Down) != 0) return Act.Down;
    float x = Math.Abs(s.LX), y = Math.Abs(s.LY);
    if (Math.Max(x, y) < dead) return Act.None;
    return x > y ? (s.LX < 0 ? Act.Left : Act.Right) : s.LY < 0 ? Act.Up : Act.Down;
  }
  public List<Act> Feed(PadState s, DateTime now, bool swap, float dead) {
    var r = new List<Act>();
    if (!Armed) { Armed = true; was = old = s.B; stuck = Direction(s, dead); held = Act.None; return r; }
    old &= s.B;
    if (Direction(s, dead) == Act.None) stuck = Act.None;
    Echo(s, now, dead);
    // a stick resting on the edge does not flicker
    Btn fresh = s.B & ~was;
    was = s.B;
    Act d = Direction(s, dead);
    if (held != Act.None && d == Act.None && Direction(s, dead * .8f) == held) d = held;
    if (d == stuck) d = Act.None;
    if (d != held) {
      held = d; count = 0; if (d != Act.None) { r.Add(d); next = now.AddMilliseconds(380); }
    } else if (d != Act.None && now >= next) { r.Add(d); count++; next = now.AddMilliseconds(count > 8 ? 60 : 110); }
    if ((fresh & Btn.South) != 0) r.Add(swap ? Act.Back : Act.Ok);
    if ((fresh & Btn.East) != 0) r.Add(swap ? Act.Ok : Act.Back);
    if ((fresh & Btn.West) != 0) r.Add(Act.Menu);
    if ((fresh & Btn.North) != 0) r.Add(Act.Search);
    if ((fresh & Btn.LB) != 0) r.Add(Act.PrevTab);
    if ((fresh & Btn.RB) != 0) r.Add(Act.NextTab);
    if ((fresh & Btn.LT) != 0) r.Add(Act.PageUp);
    if ((fresh & Btn.RT) != 0) r.Add(Act.PageDown);
    if ((fresh & Btn.Start) != 0) r.Add(Act.Settings);
    return r;
  }
}
}
