// Sound: list of outputs, switching between them, volume, soft menu clicks. Battery of wireless headsets.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace YakL {

class Output {
  public string Id, Name;
  public int Form;
  public bool Phones { get { return Form == 3 || Form == 5; } }
  public string Icon { get { return Phones ? "\uE7F6" : Form == 9 || Form == 8 ? "\uE7F4" : "\uE7F5"; } }
}

static class Audio {
  [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"),
      InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPolicy {
    int A();
    int B();
    int C();
    int D();
    int E();
    int F();
    int G();
    int H();
    int I();
    int J();
    [PreserveSig] int SetDefault([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
  }
  [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IEnum {
    int A(); [PreserveSig] int GetDefault(int flow, int role, out IDev d);
  }
  [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDev {
    [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    int B();
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
  }
  [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IVol {
    int A(); int B(); int C(); int D(); [PreserveSig] int Set(float v, ref Guid ctx); int E(); [PreserveSig] int Get(out float v);
    int F(); int G(); int H(); int I(); [PreserveSig] int SetMute(int on, ref Guid ctx); [PreserveSig] int GetMute(out int on);
  }
  static object Make(string clsid) { return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(clsid))); }
  static void Free(params object[] l) {
    foreach (var o in l) if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);
  }

  // Active outputs, read from the place Windows keeps them. No list of known brands: every device works
  public static List<Output> All() {
    if (Ui.Still)
      return new List<Output> {
        new Output { Id = "1", Name = "Headphones (Wireless headset)", Form = 3 },
        new Output { Id = "2", Name = "Speakers (Desktop speakers)", Form = 1 },
        new Output { Id = "3", Name = "TV (HDMI)", Form = 9 }
      };
    var r = new List<Output>(); const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
    try {
      using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (var root = hk.OpenSubKey(key))
          if (root != null)
            foreach (string g in root.GetSubKeyNames())
              using (var k = root.OpenSubKey(g)) using (var p = k.OpenSubKey("Properties")) {
        object st = k.GetValue("DeviceState");
        if (p == null || !(st is int) || (int)st != 1) continue;
        object form = p.GetValue("{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},0");
        string end = p.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string ?? "",
            dev = p.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string ?? "";
        r.Add(new Output {
          Id = "{0.0.0.00000000}." + g, Name = dev == "" ? end : end == "" ? dev : end + " (" + dev + ")", Form = form is int
          ? (int)form : 0
        });
      }
    } catch (Exception e) { Log.Error("audio list", e); }
    return r.OrderBy(x => x.Name).ToList();
  }
  public static string Default() {
    if (Ui.Still) return "1";
    object e = null;
    IDev d = null;
    try {
      e = Make("BCDE0395-E52F-467C-8E3D-C4579291692E");
      if (((IEnum)e).GetDefault(0, 1, out d) != 0) return "";
      string id;
      d.GetId(out id);
      return id ?? "";
    } catch (Exception x) { Log.Error("audio", x); return ""; } finally { Free(d, e); }
  }
  public static bool Use(string id) {
    if (Ui.Still) return true;
    object p = null;
    try {
      p = Make("870af99c-171d-4f9e-af0d-e63df40c2bc9");
      bool ok = true;
      for (int role = 0; role < 3; role++) ok &= ((IPolicy)p).SetDefault(id, role) == 0;
      return ok;
    } catch (Exception e) { Log.Error("audio switch", e); return false; } finally { Free(p); }
  }
  // The next output: among the chosen ones, or among all when nothing is chosen
  public static Output Next(List<Output> all, string now, List<string> favs) {
    var l = all.Where(x => favs.Contains(x.Id)).ToList();
    if (l.Count < 2) l = all;
    if (l.Count == 0) return null;
    int k = l.FindIndex(x => string.Equals(x.Id, now, StringComparison.OrdinalIgnoreCase));
    return l[(k + 1) % l.Count];
  }
  static T Volume<T>(Func<IVol, T> f, T fail) {
    object e = null, v = null;
    IDev d = null;
    try {
      e = Make("BCDE0395-E52F-467C-8E3D-C4579291692E");
      if (((IEnum)e).GetDefault(0, 1, out d) != 0) return fail;
      var iid = typeof(IVol).GUID;
      if (d.Activate(ref iid, 1, IntPtr.Zero, out v) != 0) return fail;
      return f((IVol)v);
    } catch { return fail; } finally { Free(v, d, e); }
  }
  // Muted with a key of the keyboard: the level is kept, but nothing is heard
  public static bool Muted {
    get { return Volume(v => { int on; return v.GetMute(out on) == 0 && on != 0; }, false); }
    set { if (!Ui.Still) Volume(v => { var g = Guid.Empty; return v.SetMute(value ? 1 : 0, ref g); }, 0); }
  }
  // Louder also takes the mute away, as the keys do
  public static void Step(int d) { if (d > 0 && Muted) Muted = false; else Level = Level + d * 5; }
  // In per cent. Returns what is heard now, -1: there is no output
  public static int Add(int d) {
    int was = Level;
    if (was < 0 || d == 0) return was < 0 ? -1 : Muted ? 0 : was;
    if (d > 0 && Muted) Muted = false;
    Level = was + d;
    return Muted ? 0 : Level;
  }
  public static int Level {
    get { return Volume(v => { float x; return v.Get(out x) == 0 ? (int)Math.Round(x * 100) : -1; }, -1); }
    set { if (!Ui.Still) Volume(v => { var g = Guid.Empty; return v.Set(Math.Max(0, Math.Min(100, value)) / 100f, ref g); }, 0); }
  }

  // ---------- menu clicks: drawn here, no sound files ----------
  static readonly Dictionary<string, System.Media.SoundPlayer> notes = new Dictionary<string, System.Media.SoundPlayer>();
  public static byte[] Note(double hz, int ms, double loud) {
    const int rate = 44100;
    int n = rate * ms / 1000;
    var m = new MemoryStream();
    var w = new BinaryWriter(m);
    w.Write(Encoding.ASCII.GetBytes("RIFF"));
    w.Write(36 + n * 2);
    w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
    w.Write(16);
    w.Write((short)1);
    w.Write((short)1);
    w.Write(rate);
    w.Write(rate * 2);
    w.Write((short)2);
    w.Write((short)16);
    w.Write(Encoding.ASCII.GetBytes("data"));
    w.Write(n * 2);
    for (int k = 0; k < n; k++) {
      double t = (double)k / rate, a = Math.Min(1, k / 120.0) * Math.Exp(-t * 5000 / ms);
      w.Write((short)(32767 * loud * a * (Math.Sin(2 * Math.PI * hz * t) * .8 + Math.Sin(4 * Math.PI * hz * t) * .2)));
    }
    return m.ToArray();
  }
  public static void Click(string kind) {
    if (Ui.Still || !Settings.Bool("sounds")) return;
    try {
      System.Media.SoundPlayer p;
      if (!notes.TryGetValue(kind, out p)) {
        byte[] b = kind == "ok" ? Note(660, 130, .07) : kind == "back" ? Note(330, 110, .06) : Note(520, 45, .035);
        p = new System.Media.SoundPlayer(new MemoryStream(b));
        p.Load();
        notes[kind] = p;
      }
      p.Play();
    } catch { }
  }
}

class Charge { public string Name; public int Level; }

// Bluetooth devices report their charge to Windows. USB-dongle headsets do not: for them the user can point to
// HeadsetControl (a separate open-source program), it knows many models
static class Battery {
  [StructLayout(LayoutKind.Sequential)] struct PropKey {
    public Guid G; public int Id; public PropKey(string g, int id) { G = new Guid(g); Id = id; }
  }
  [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_List_SizeW(out int len, string filter,
      int flags);
  [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_ID_ListW(string filter, char[] buf,
      int len, int flags);
  [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out int node, string id, int flags);
  [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(int node, ref PropKey k,
      out int type, byte[] buf, ref int len, int flags);
  static List<string> Ids(string bus) {
    int n;
    if (CM_Get_Device_ID_List_SizeW(out n, bus, 0x101) != 0 || n < 2) return new List<string>();
    var b = new char[n];
    return CM_Get_Device_ID_ListW(bus, b, n, 0x101) != 0 ? new List<string>() : new string(b)
        .Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries).ToList();
  }
  static byte[] Prop(string id, PropKey k) {
    int node, type, n = 1024;
    if (CM_Locate_DevNodeW(out node, id, 0) != 0) return null;
    var b = new byte[n];
    return CM_Get_DevNode_PropertyW(node, ref k, out type, b, ref n, 0) == 0 && n > 0 ? b.Take(n).ToArray() : null;
  }
  static string Address(string id) {
    return Regex.Match(id, @"(?<![0-9A-F])(?!0{12})[0-9A-F]{12}(?![0-9A-F])", Rx.Any).Value.ToUpperInvariant();
  }
  public static List<Charge> Bluetooth() {
    var level = new PropKey("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
    var name = new PropKey("B725F130-47EF-101A-A5F1-02608C9EEBAC", 10);
    var linked = new PropKey("83DA6326-97A6-4088-9453-A1923F573B29", 15);
    var r = new Dictionary<string, Charge>();
    try {
      var ids = Ids("BTHENUM").Concat(Ids("BTHLE")).ToList();
      var roots = ids.Where(x => x.IndexOf(@"\DEV_", StringComparison.OrdinalIgnoreCase) > 0).ToList();
      foreach (string id in ids) {
        var l = Prop(id, level);
        string a = Address(id);
        if (l == null || l[0] > 100 || a == "" || r.ContainsKey(a)) continue;
        string dev = roots.FirstOrDefault(x => Address(x) == a) ?? id;
        var on = Prop(dev, linked);
        if (on != null && on[0] == 0) continue;
        var n = Prop(dev, name);
        r[a] = new Charge { Name = n == null ? "Bluetooth" : Encoding.Unicode.GetString(n).TrimEnd('\0'), Level = l[0] };
      }
    } catch (Exception e) { Log.Error("bluetooth battery", e); }
    return r.Values.ToList();
  }
  public static List<Charge> FromTool() {
    string f = Settings.Str("headsetTool"); if (f == "" || !File.Exists(f)) return new List<Charge>();
    try {
      using (var p = Process.Start(new ProcessStartInfo(f, "-b -o json") { UseShellExecute = false, CreateNoWindow = true,
          RedirectStandardOutput = true })) {
        var read = p.StandardOutput.ReadToEndAsync();
        if (!p.WaitForExit(6000)) { p.Kill(); return new List<Charge>(); }
        return ParseTool(read.Result);
      }
    } catch (Exception e) { Log.Error("headset tool", e); return new List<Charge>(); }
  }
  public static List<Charge> ParseTool(string json) {
    var r = new List<Charge>();
    foreach (var d in J.List(J.Parse(json), "devices")) {
      long l = J.Num(d, "battery", "level");
      if (J.Str(d, "battery", "status") == "BATTERY_UNAVAILABLE" || J.Get(d, "battery", "level") == null || l < 0 || l > 100)
        continue;
      string n = J.Str(d, "device");
      r.Add(new Charge { Name = n == "" ? J.Str(d, "product") : n, Level = (int)l });
    }
    return r;
  }
}
}
