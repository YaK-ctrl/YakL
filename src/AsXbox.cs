// Old games know only the Xbox controller. While such a game runs, every connected PlayStation controller is shown to it as an
// Xbox 360 one, with rumble. Works through two free drivers of Nefarius that the user installs: ViGEmBus makes the pretended
// controller, HidHide hides the real one, so that the game does not see every press twice. Without a game nothing is changed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace YakL {

struct XPadState { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }

// The reports of DualSense and DualShock 4, by cable and by Bluetooth
static class SonyPad {
  public static bool Parse(byte[] b, int n, bool ds4, out XPadState s) {
    s = new XPadState();
    int o, k, t;      // sticks, buttons, triggers
    if (ds4) {
      if (n >= 33 && b[0] == 0x11) o = 3; else if (n >= 10 && b[0] == 0x01) o = 1; else return false;
      k = o + 4;
      t = o + 7;
    }
    else if (n >= 64 && b[0] == 0x01) { o = 1; k = 8; t = 5; }
    else if (n >= 64 && b[0] == 0x31) { o = 2; k = 9; t = 6; }
    else if (n >= 10 && b[0] == 0x01) { o = 1; k = 5; t = 8; }
    else return false;
    s.LX = (short)(b[o] * 257 - 32768);
    s.LY = (short)(32767 - b[o + 1] * 257);
    s.RX = (short)(b[o + 2] * 257 - 32768);
    s.RY = (short)(32767 - b[o + 3] * 257);
    s.LT = b[t];
    s.RT = b[t + 1];
    int d = b[k] & 15, a = b[k], c = b[k + 1], w = 0;
    if (d == 7 || d <= 1) w |= 1;
    if (d >= 3 && d <= 5) w |= 2;
    if (d >= 5 && d <= 7) w |= 4;
    if (d >= 1 && d <= 3) w |= 8;
    if ((a & 0x20) != 0) w |= 0x1000;
    if ((a & 0x40) != 0) w |= 0x2000;
    if ((a & 0x10) != 0) w |= 0x4000;
    if ((a & 0x80) != 0) w |= 0x8000;
    if ((c & 1) != 0) w |= 0x100;
    if ((c & 2) != 0) w |= 0x200;
    if ((c & 0x10) != 0) w |= 0x20;
    if ((c & 0x20) != 0) w |= 0x10;
    if ((c & 0x40) != 0) w |= 0x40;
    if ((c & 0x80) != 0) w |= 0x80;
    if ((b[k + 2] & 1) != 0) w |= 0x400;
    s.Buttons = (ushort)w;
    return true;
  }
  public static uint Crc(byte[] b, int from, int n, uint crc) {
    crc = ~crc;
    for (int i = from; i < from + n; i++) {
      crc ^= b[i];
      for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320u : crc >> 1;
    }
    return ~crc;
  }
  // Only the motors: the light and the triggers are not mentioned, so they stay as they are
  public static byte[] Rumble(bool ds4, bool bt, int len, byte strong, byte weak, ref int seq) {
    var r = new byte[Math.Max(len, bt ? 78 : ds4 ? 32 : 48)];
    if (ds4) {
      int o = bt ? 3 : 1;
      if (bt) { r[0] = 0x11; r[1] = 0xC0; } else r[0] = 0x05;
      r[o] = 0x01;
      r[o + 3] = weak;
      r[o + 4] = strong;
    } else {
      int o = bt ? 3 : 1;
      if (bt) { r[0] = 0x31; r[1] = (byte)((seq & 15) << 4); seq++; r[2] = 0x10; } else r[0] = 0x02;
      r[o] = 0x03;
      r[o + 2] = weak;
      r[o + 3] = strong;
    }
    if (bt) BitConverter.GetBytes(Crc(r, 0, 74, Crc(new byte[] { 0xA2 }, 0, 1, 0))).CopyTo(r, 74);
    return r;
  }
}

static class AsXbox {
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string n,
      uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr i, int ni,
      IntPtr o, int no, IntPtr ret, IntPtr ov);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr ov, out int n,
      bool wait);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, byte[] b, int n, out int got, IntPtr ov);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, byte[] b, int n, out int done,
      IntPtr ov);
  [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int n);
  [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
  [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
  [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, [Out] ushort[] caps);
  static readonly Guid Bus = new Guid("96E42B22-F5E9-42F8-B043-ED0F932F014F");
  public const string BusSite = "https://github.com/nefarius/ViGEmBus/releases/latest",
      HideSite = "https://github.com/nefarius/HidHide/releases/latest";
  static string Cli {
    get {
      return Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? @"C:\Program Files",
          @"Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe");
    }
  }
  public static bool HasBus { get { try { return Pads.Interfaces(Bus).Count > 0; } catch (Exception e) { Log.Error("driver", e); return false; } } }
  public static bool HasHide { get { return File.Exists(Cli); } }
  public static List<string> Skip = new List<string>();      // for a check: controllers that are not touched
  static List<string> Real() { return Pads.HidPaths().Where(p => Pads.SonyModel(p) != null && !Skip.Contains(p)).ToList(); }
  // \\?\hid#vid_...#8&39#{guid} -> HID\VID_...\8&39
  public static string Instance(string path) {
    var p = path.Substring(4).Split('#');
    return string.Join("\\", p.Take(p.Length - 1)).ToUpperInvariant();
  }

  // ---------- hiding the real one ----------
  static readonly object cloak = new object();
  static string Marker { get { return Paths.In("hidden-pads.txt"); } }
  static bool Tool(string args) { return Tell(args) != null; }
  // What the program has answered. Null: it did not work
  static string Tell(string args) {
    try {
      using (var p = Process.Start(new ProcessStartInfo(Cli, args) {
        UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true
      })) {
        p.StandardInput.Close();
        var said = p.StandardOutput.ReadToEndAsync();
        if (!p.WaitForExit(4000)) { p.Kill(); Log.Write("HidHide does not answer"); return null; }
        if (p.ExitCode != 0) Log.Write("HidHide: " + p.ExitCode + " " + said.Result.Trim());
        return p.ExitCode == 0 ? said.Result : null;
      }
    } catch (Exception e) { Log.Error("HidHide", e); return null; }
  }
  // Somebody may use HidHide for his own controllers: what he has hidden stays hidden, and his switch stays as it was
  const string WasOn = "it was on before";
  public static List<string> Free(List<string> pads, string listed) {
    return pads.Where(x => (listed ?? "").IndexOf("\"" + x + "\"", StringComparison.OrdinalIgnoreCase) < 0).ToList();
  }
  static List<string> Hidden() {
    try { return File.Exists(Marker) ? File.ReadAllLines(Marker).Where(x => x.StartsWith(@"HID\")).ToList() : new List<string>(); }
    catch (IOException) { return new List<string>(); }
  }
  static void Hide(List<string> pads) {
    if (!HasHide || pads.Count == 0) return;
    lock (cloak) {
      var was = Hidden();
      var fresh = pads.Select(Instance).Except(was).ToList();
      if (fresh.Count == 0) return;
      bool first = !File.Exists(Marker);
      fresh = Free(fresh, Tell("--dev-list"));
      if (first && (Tell("--cloak-state") ?? "").Contains("--cloak-on")) was.Insert(0, WasOn);
      else if (!first && File.ReadAllLines(Marker).Contains(WasOn)) was.Insert(0, WasOn);
      if (fresh.Count == 0) { Tool("--app-reg \"" + Paths.Exe + "\""); return; }
      // Written down before anything is hidden: after a power cut the next start brings the controller back
      File.WriteAllLines(Marker, was.Concat(fresh));
      if (!Tool("--app-reg \"" + Paths.Exe + "\"" + string.Concat(fresh.Select(x => " --dev-hide \"" + x + "\"")) + " --cloak-on")) Unhide();
    }
  }
  // Also called at every start of the launcher
  public static void Unhide() {
    lock (cloak)
      try {
        if (!File.Exists(Marker)) return;
        var l = Hidden();
        string off = File.ReadAllLines(Marker).Contains(WasOn) ? "" : "--cloak-off";
        if (l.Count == 0 || !HasHide || Tool((string.Concat(l.Select(x => "--dev-unhide \"" + x + "\" ")) + off).Trim()))
          File.Delete(Marker);
      } catch (Exception e) { Log.Error("the controller stays hidden", e); }
  }

  // ---------- the pretended one ----------
  class Seat { public int Serial; public volatile int Motors; public string Path = ""; public volatile bool Busy; }
  static readonly object gate = new object();
  static Thread worker;
  static volatile int turn;
  static volatile bool on;
  public static bool On { get { return on; } }      // the pretended controllers are not shown in the launcher as new ones
  public static void Start() {
    lock (gate) {
      if (worker != null && worker.IsAlive) return;      // the game was started once more: the controller must not disappear
      int me = ++turn;
      on = true;
      worker = new Thread(() => Run(me)) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "as xbox" };
      worker.Start();
    }
  }
  public static void Stop() {
    lock (gate) {
      if (worker == null) return;
      turn++;
      worker.Join(2500);
      worker = null;
      on = false;
      Unhide();
    }
  }
  static bool Ioctl(SafeFileHandle h, uint code, byte[] data, int wait = -1) {
    // The driver answers later into the same memory, so it must not move or disappear in the meantime
    IntPtr m = Marshal.AllocHGlobal(data.Length + 64), ov = (IntPtr)((long)m + data.Length + (8 - data.Length % 8) % 8);
    using (var ev = new ManualResetEvent(false))
      try {
        Marshal.Copy(data, 0, m, data.Length);
        Marshal.StructureToPtr(new NativeOverlapped { EventHandle = ev.SafeWaitHandle.DangerousGetHandle() }, ov, false);
        bool ok = DeviceIoControl(h, code, m, data.Length, m, data.Length, IntPtr.Zero, ov);
        int n;
        if (!ok && Marshal.GetLastWin32Error() != 997) return false;
        if (wait >= 0 && !ev.WaitOne(wait)) { CancelIoEx(h, ov); GetOverlappedResult(h, ov, out n, true); return false; }
        if (!GetOverlappedResult(h, ov, out n, true)) return false;
        Marshal.Copy(m, data, 0, data.Length);
        return true;
      } finally { Marshal.FreeHGlobal(m); }
  }
  static uint Code(int i, int access) { return (uint)(0x2A << 16 | access << 14 | (0x801 + i) << 2); }
  static byte[] Pack(params object[] v) {
    var m = new MemoryStream();
    var w = new BinaryWriter(m);
    foreach (object x in v)
      if (x is int) w.Write((int)x); else if (x is ushort) w.Write((ushort)x); else if (x is short) w.Write((short)x); else w.Write((byte)x);
    return m.ToArray();
  }
  public static byte[] Report(int serial, XPadState s) { return Pack(20, serial, s.Buttons, s.LT, s.RT, s.LX, s.LY, s.RX, s.RY); }
  static Seat Plug(SafeFileHandle bus, int me) {
    for (int k = 1; k <= 8; k++) {
      if (!Ioctl(bus, Code(0, 2), Pack(16, k, 0, (ushort)0x045E, (ushort)0x028E))) continue;
      Ioctl(bus, Code(3, 2), Pack(8, k), 2000);
      var s = new Seat { Serial = k };
      // The driver holds this question until the game wants to rumble
      new Thread(() => {
        while (me == turn) {
          var q = Pack(12, s.Serial, (byte)0, (byte)0, (byte)0, (byte)0);
          try { if (!Ioctl(bus, Code(0x200, 3), q)) { Thread.Sleep(100); continue; } } catch (ObjectDisposedException) { return; }
          s.Motors = q[8] << 8 | q[9];
        }
      }) { IsBackground = true, Name = "rumble" }.Start();
      return s;
    }
    Log.Write("the pretended controller was not made: " + Marshal.GetLastWin32Error());
    return null;
  }
  static void Run(int me) {
    SafeFileHandle bus = null;
    var seats = new List<Seat>();
    var live = new Dictionary<string, Thread>();
    try {
      string at = Pads.Interfaces(Bus).FirstOrDefault();
      if (at == null) { Log.Write("no driver ViGEmBus"); return; }
      bus = CreateFileW(at, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000080, IntPtr.Zero);
      if (bus.IsInvalid || !Ioctl(bus, Code(2, 2), Pack(8, 1))) { Log.Write("ViGEmBus does not answer: " + Marshal.GetLastWin32Error()); return; }
      Hide(Real());
      // One is there from the first moment: many games look for a controller only while they start
      var first = Plug(bus, me);
      if (first == null) return;
      seats.Add(first);
      Log.Write("the controller is shown as an Xbox one");
      while (me == turn) {
        var pads = Real();
        Hide(pads);
        foreach (string p in pads) {
          Thread had;
          if (live.TryGetValue(p, out had) && had.IsAlive) continue;
          // Everybody keeps his own place, also after the battery was changed
          var seat = seats.FirstOrDefault(s => s.Path == p) ?? seats.FirstOrDefault(s => !s.Busy);
          if (seat == null && seats.Count < 4) { seat = Plug(bus, me); if (seat != null) seats.Add(seat); }
          if (seat == null) continue;
          seat.Path = p;
          seat.Busy = true;
          var b = bus;
          string path = p;
          live[p] = new Thread(() => {
            try { Bridge(b, path, seat, me); } catch (Exception e) { Log.Error("as xbox", e); }
            seat.Busy = false;
          }) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "as xbox pad" };
          live[p].Start();
        }
        for (int k = 0; k < 10 && me == turn; k++) Thread.Sleep(50);
      }
      foreach (var t in live.Values) t.Join(500);
    } catch (Exception e) { Log.Error("as xbox", e); }
    finally {
      if (bus != null && !bus.IsInvalid) foreach (var s in seats) Ioctl(bus, Code(1, 2), Pack(8, s.Serial));
      if (seats.Count > 0) { Thread.Sleep(50); Log.Write("the pretended controller is gone"); }
      if (bus != null) bus.Close();
    }
  }
  static void Bridge(SafeFileHandle bus, string path, Seat seat, int me) {
    bool ds4 = Pads.SonyModel(path) == "DualShock 4";
    using (var h = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
      using (var o = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) {
        IntPtr pp;
        if (h.IsInvalid || !HidD_GetPreparsedData(h, out pp)) { Log.Write("the controller does not open: " + Marshal.GetLastWin32Error()); Thread.Sleep(1500); return; }
        var caps = new ushort[32];
        HidP_GetCaps(pp, caps);
        HidD_FreePreparsedData(pp);
        bool bt = caps[2] > 64 || path.ToLowerInvariant().Contains("{00001124");
        // By Bluetooth a controller tells everything only after this question
        if (bt) { var f = new byte[Math.Max((int)caps[4], 64)]; f[0] = 5; HidD_GetFeature(h, f, f.Length); }
        var b = new byte[Math.Max((int)caps[2], 64)];
        XPadState last = new XPadState(), s;
        int got, done, seq = 0, sent = 0;
        while (me == turn) {
          if (!ReadFile(h, b, b.Length, out got, IntPtr.Zero)) break;
          if (SonyPad.Parse(b, got, ds4, out s)) {
            // The big button belongs to the launcher when it is used there
            if (Settings.Bool("padWake")) s.Buttons &= 0xFBFF;
            if (!s.Equals(last)) { if (!Ioctl(bus, Code(0x201, 2), Report(seat.Serial, s))) break; last = s; }
          }
          int m = seat.Motors;
          if (m == sent || o.IsInvalid) continue;
          sent = m;
          var r = SonyPad.Rumble(ds4, bt, caps[3], (byte)(m >> 8), (byte)m, ref seq);
          WriteFile(o, r, r.Length, out done, IntPtr.Zero);
        }
        if (sent != 0 && !o.IsInvalid) { var r = SonyPad.Rumble(ds4, bt, caps[3], 0, 0, ref seq); WriteFile(o, r, r.Length, out done, IntPtr.Zero); }
        // A button that was held at the end must not stay pressed
        if (me == turn) Ioctl(bus, Code(0x201, 2), Report(seat.Serial, new XPadState()));
      }
  }

  // ---------- menus ----------
  public static bool For(Game g) { return g.AsXbox && !g.IsApp && Settings.Bool("asXbox"); }
  public static Entry Row(Win w, Game g) {
    if (!Settings.Bool("asXbox") || !g.AsXbox && Pads.List.All(p => p.Kind != "ps")) return null;
    return new Entry { Text = L.T("asx.title"), Value = () => L.T(g.AsXbox ? "asx.on" : "asx.off"), Do = () => Turn(w, g) };
  }
  static void Turn(Win w, Game g) {
    if (!g.AsXbox && !HasBus) { Setup(w); return; }
    g.AsXbox = !g.AsXbox;
    Library.Keep(g);
    w.Toast(L.T(!g.AsXbox ? "done" : HasHide ? "asx.ready" : "asx.twice"));
  }
  public static string Status { get { return L.T(!HasBus ? "asx.nodriver" : HasHide ? "asx.good" : "asx.half"); } }
  // Nothing is downloaded by the launcher: the pages of the author are opened
  public static void Setup(Win w) {
    var p = Popup.Menu(L.T("asx.setup"), new[] {
      new Entry { Text = "1.  ViGEmBus", Value = () => HasBus ? "✓" : "›", Stay = true, Do = () => Runner.Web(BusSite) },
      new Entry { Text = "2.  HidHide", Value = () => HasHide ? "✓" : "›", Stay = true, Do = () => Runner.Web(HideSite) },
      new Entry { Text = L.T("close"), Do = () => { } }
    });
    p.Text = L.T("asx.text");
    w.Show(p);
  }
}
}
