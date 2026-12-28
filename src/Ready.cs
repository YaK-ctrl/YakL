// A look before a game starts: is its sound off in Windows, is the disk full, does the video card hold the frames down.
// And before an installation: is there enough room.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace YakL {

static class Ready {
  public class Fact { public string Kind = "", Text = ""; }
  public static Func<Game, List<Fact>> Look = LookNow;
  static readonly object gate = new object();
  static Dictionary<string, object> said;      // what the player has heard already
  static string FilePath { get { return Paths.In("cache", "ready.json"); } }
  static bool Heard(string key) {
    lock (gate) {
      if (said == null) said = J.Load(FilePath) as Dictionary<string, object> ?? new Dictionary<string, object>();
      return said.ContainsKey(key);
    }
  }
  static void Hear(string key) {
    if (Heard(key)) return;
    lock (gate) {
      said[key] = 1;
      try { J.Save(FilePath, said); } catch (Exception e) { Log.Error("ready", e); }
    }
  }
  const long Little = 5L << 30;
  public static List<Fact> LookNow(Game g) {
    var r = new List<Fact>();
    if (Test.NoDialogs || Ui.Still) return r;
    if (g.Dir != "" && !Heard("sound:" + g.Id) && Muted(g.Dir, g.Sound)) r.Add(new Fact { Kind = "sound", Text = L.T("ready.sound") });
    if (g.Dir != "" && !Heard("room:" + g.Id))
      try {
        string at = Path.GetPathRoot(g.Dir);
        long free = new DriveInfo(at).AvailableFreeSpace;
        if (free < Little) r.Add(new Fact { Kind = "room", Text = L.T("ready.room", at.TrimEnd('\\').ToUpperInvariant(), Disk.Say(free)) });
      } catch (Exception e) { if (!(e is IOException || e is ArgumentException || e is UnauthorizedAccessException)) throw; }
    int chill = Heard("chill") ? 0 : Chill();
    if (chill > 0 && chill < 50) r.Add(new Fact { Kind = "chill", Text = L.T("ready.chill", chill) });
    return r;
  }
  // true: a question is on the screen, the game waits for the answer
  public static bool Asks(Win w, Game g, Action go) {
    if (g.IsApp || g.Store == "demo" || !Settings.Bool("readyCheck")) return false;
    List<Fact> l;
    try { l = Look(g); } catch (Exception e) { Log.Error("ready", e); return false; }
    if (l.Count == 0) return false;
    bool sound = l.Any(x => x.Kind == "sound");
    // Said once. The sound is asked about until the player answers that silence is fine
    Action rest = () => { foreach (var x in l) if (x.Kind != "sound") Hear(x.Kind == "chill" ? "chill" : x.Kind + ":" + g.Id); };
    var i = new List<Entry>();
    if (sound) i.Add(new Entry { Icon = "\uE767", Text = L.T("ready.loud"), Do = () => { rest(); SoundUp(g); go(); } });
    i.Add(new Entry {
      Icon = "\uE768", Text = L.T(sound ? "ready.silent" : "game.play"),
      Do = () => { rest(); if (sound) Hear("sound:" + g.Id); go(); }
    });
    if (l.Any(x => x.Kind == "room")) i.Add(new Entry { Icon = "\uEDA2", Text = L.T("room.what"), Do = () => w.Push(Disk.Page(w)) });
    i.Add(new Entry { Icon = "\uE711", Text = L.T("cancel"), Do = () => { } });
    var p = Popup.Menu(g.Title, i);
    p.Text = string.Join("\n", l.Select(x => x.Text));
    w.Show(p);
    return true;
  }

  // ---------- the sound of one program, as Windows remembers it ----------
  const string Store = @"Software\Microsoft\Internet Explorer\LowRegistry\Audio\PolicyConfig\PropertyStore",
      Levels = "{219ED5A0-9CBF-4F3A-B927-37C9E5C5F14F}";
  // The name of the output without the number of its instance: it is written so in both places
  public static string Bare(string v) {
    int k = v.IndexOf("#{6994", StringComparison.OrdinalIgnoreCase);
    if (k > 0) v = v.Substring(0, k);
    return string.Join("#", v.Split('#').Take(2)).ToLowerInvariant();
  }
  static string Device(string id) {
    int k = (id ?? "").LastIndexOf('{');
    if (k < 0) return "";
    using (var r = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
      using (var p = r.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + id.Substring(k) + @"\Properties")) {
        string v = p == null ? null : p.GetValue("{233164c8-1b2c-4c7d-bc68-b671687a2567},1") as string;
        return v == null ? "" : Bare(v);
      }
  }
  // Two small records of Windows: the level is a number, the mute is yes or no
  public static bool Silent(byte[] level, byte[] mute) {
    return mute != null && mute.Length >= 10 && mute[0] == 11 && (mute[8] | mute[9]) != 0
        || level != null && level.Length >= 12 && level[0] == 4 && BitConverter.ToSingle(level, 8) < .02f;
  }
  // The record names the output, then the program without the letter of its disk: "...|\Device\HarddiskVolume3\Games\x\x.exe%b..."
  public static bool About(string record, string device, string dir) {
    int c = (record ?? "").IndexOf('|');
    if (c < 0 || device == "" || dir.Length < 4) return false;
    int h = record.IndexOf(@"\Device\HarddiskVolume", c, StringComparison.OrdinalIgnoreCase);
    int q = h < 0 ? -1 : record.IndexOf('\\', h + 22);
    string tail = dir.Substring(2).TrimEnd('\\') + "\\";
    return q >= 0 && string.Compare(record, q, tail, 0, tail.Length, StringComparison.OrdinalIgnoreCase) == 0
        && Bare(record.Substring(0, c)) == device;
  }
  static bool Muted(string dir, string output) {
    try {
      string dev = Device(output != "" ? output : Audio.Default());
      if (dev == "") return false;
      using (var r = Registry.CurrentUser.OpenSubKey(Store)) {
        if (r == null) return false;
        foreach (string n in r.GetSubKeyNames())
          using (var k = r.OpenSubKey(n)) {
            if (k == null || !About(k.GetValue("") as string, dev, dir)) continue;
            using (var s = k.OpenSubKey(Levels)) if (s != null && Silent(s.GetValue("3") as byte[], s.GetValue("5") as byte[])) return true;
          }
      }
    } catch (Exception e) { Log.Error("sound of the game", e); }
    return false;
  }
  // When the game appears, Windows gives it a line in the mixer: the sound is turned on there. Other programs are not touched
  static void SoundUp(Game g) {
    new Thread(() => {
      try {
        for (int k = 0; k < 90; k++) {
          Thread.Sleep(2000);
          var ids = new HashSet<int>(Runner.Inside(g.Dir));
          if (ids.Count > 0 && Mixer.Up(ids) > 0) { Log.Write("sound is on: " + g.Title); return; }
        }
      } catch (Exception e) { Log.Error("sound of the game", e); }
    }) { IsBackground = true, Name = "sound of the game" }.Start();
  }

  // ---------- Radeon Chill lowers the frame rate while little moves on the screen ----------
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Card {
    public int Size;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
    public int Flags;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
  }
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string d, int n, ref Card x, int f);
  static int Int(object o) {
    var b = o as byte[];
    return o is int ? (int)o : b != null && b.Length >= 4 ? BitConverter.ToInt32(b, 0) : -1;
  }
  // The lowest frame rate it allows. 0: it is off, or the card is of another maker
  static int Chill() {
    try {
      string id = "";
      var d = new Card { Size = Marshal.SizeOf(typeof(Card)) };
      for (int n = 0; EnumDisplayDevicesW(null, n, ref d, 0); n++) {
        if ((d.Flags & 4) != 0) { id = d.Id; break; }
        d.Size = Marshal.SizeOf(typeof(Card));
      }
      if (!id.StartsWith(@"PCI\VEN_1002", StringComparison.OrdinalIgnoreCase)) return 0;
      using (var e = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id)) {
        if (e == null) return 0;
        foreach (string n in e.GetSubKeyNames())
          using (var k = e.OpenSubKey(n)) {
            string driver = k == null ? null : k.GetValue("Driver") as string;
            if (driver == null) continue;
            using (var c = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + driver)) {
              if (c == null || Int(c.GetValue("KMD_ChillEnabled")) != 1) continue;
              return Math.Max(1, Int(c.GetValue("KMD_ChillMinFps")));
            }
          }
      }
    } catch (Exception e) { Log.Error("chill", e); }
    return 0;
  }
}

// Volume of single programs
static class Mixer {
  [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IEnum {
    int A(); [PreserveSig] int GetDefault(int flow, int role, out IDev d);
  }
  [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDev {
    [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
  }
  [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IManager {
    int A(); int B(); [PreserveSig] int GetSessions(out ISessions l);
  }
  [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISessions {
    [PreserveSig] int Count(out int n); [PreserveSig] int Get(int n, [MarshalAs(UnmanagedType.IUnknown)] out object s);
  }
  [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISession {
    int A(); int B(); int C(); int D(); int E(); int F(); int G(); int H(); int I(); int J(); int K(); [PreserveSig] int Pid(out int p);
  }
  [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ILevel {
    [PreserveSig] int Set(float v, ref Guid g); [PreserveSig] int Get(out float v);
    [PreserveSig] int SetMute(int m, ref Guid g); [PreserveSig] int GetMute(out int m);
  }
  // How many lines of the mixer belong to these programs. Silent ones are turned on, unless look
  public static int Up(HashSet<int> ids, bool look = false) {
    int n = 0;
    object e = null, m = null;
    IDev d = null;
    ISessions l = null;
    try {
      e = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
      if (((IEnum)e).GetDefault(0, 1, out d) != 0) return 0;
      var iid = typeof(IManager).GUID;
      if (d.Activate(ref iid, 23, IntPtr.Zero, out m) != 0 || ((IManager)m).GetSessions(out l) != 0) return 0;
      int count;
      l.Count(out count);
      for (int k = 0; k < count; k++) {
        object s;
        if (l.Get(k, out s) != 0) continue;
        try {
          int id;
          ((ISession)s).Pid(out id);
          if (!ids.Contains(id)) continue;
          n++;
          if (look) continue;
          var v = (ILevel)s;
          var g = Guid.Empty;
          int mute;
          float level;
          if (v.GetMute(out mute) == 0 && mute != 0) v.SetMute(0, ref g);
          if (v.Get(out level) == 0 && level < .02f) v.Set(1, ref g);
        } finally { Marshal.ReleaseComObject(s); }
      }
    } finally { foreach (var o in new[] { l, m, d, e }) if (o != null) Marshal.ReleaseComObject(o); }
    return n;
  }
}

// How much room a game needs, by its page in Steam
static class Room {
  static readonly Regex Asks = new Regex(@"(?:Storage|Hard\s*(?:Drive|Disk)(?:\s*Space)?)\s*:?\s*(\d{1,4}(?:[.,]\d+)?)\s*(TB|GB|MB)\b", Rx.Any);
  public static long Parse(string json) {
    long best = 0;
    string t = Regex.Replace(Regex.Replace((json ?? "").Replace("\\/", "/").Replace("\\u003C", "<").Replace("\\u003E", ">"), "<[^>]+>", " "), @"\\[a-z]", " ");
    foreach (Match m in Asks.Matches(t)) {
      double v;
      if (!double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
      string z = m.Groups[2].Value.ToUpperInvariant();
      best = Math.Max(best, (long)(v * (1L << (z == "TB" ? 40 : z == "GB" ? 30 : 20))));
    }
    return best;
  }
  public static long Need(string id) {
    return Parse(Net.Cached("https://store.steampowered.com/api/appdetails?filters=basic&l=english&appids=" + id, "room_" + id + ".json", 30));
  }
  // Steam asks for the disk itself, so the one with the most room counts
  static string Free(out long free) {
    string best = "";
    free = -1;
    foreach (string d in SteamStore.Libraries(SteamStore.Root).Select(Path.GetPathRoot).Distinct(StringComparer.OrdinalIgnoreCase))
      try {
        long n = new DriveInfo(d).AvailableFreeSpace;
        if (n > free) { free = n; best = d.TrimEnd('\\').ToUpperInvariant(); }
      } catch (Exception e) { if (!(e is IOException || e is ArgumentException || e is UnauthorizedAccessException)) throw; }
    return best;
  }
  public static string Tell(long need, long free, string disk) {
    return free < 0 ? "" : need <= 0 ? L.T("room.free", disk, Disk.Say(free))
        : L.T(need > free ? "room.little" : "room.enough", Disk.Say(need), disk, Disk.Say(free));
  }
  // The question stands at once, the answer about the room comes into it a moment later
  public static void Install(Win w, Game g) {
    var p = Popup.Menu(g.Title, new[] {
      new Entry { Icon = "\uE896", Text = L.T("away.install"), Do = () => { Runner.Store(g.Uri); w.Toast(L.T("away.sent")); } },
      new Entry { Icon = "\uEDA2", Text = L.T("room.what"), Do = () => w.Push(Disk.Page(w)) },
      new Entry { Icon = "\uE711", Text = L.T("cancel"), Do = () => { } }
    });
    p.Text = L.T("away.ask") + "\n" + L.T("room.look");
    w.Show(p);
    if (Ui.Still || Test.NoDialogs) return;
    Work.Run("room", () => {
      string says = "";
      try { long free; string disk = Free(out free); says = Tell(Need(g.SteamId), free, disk); }
      finally { w.Later(() => p.Say(L.T("away.ask") + "\n" + says)); }
    });
  }
}
}
