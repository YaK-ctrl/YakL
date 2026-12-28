// Emulated games (beta). The user names an emulator and a folder with games, every game file becomes a card.
// Nothing is downloaded except covers: emulators and games are the user's own.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

namespace YakL {

class Emulator {
  public string Exe = "", Args = "", Folder = "";
  public string Name { get { return Path.GetFileNameWithoutExtension(Exe); } }
}

class EmuStore : IStore {
  public string Id { get { return "emu"; } }
  public string Name { get { return L.T("store.emu"); } }

  // ---------- systems ----------
  // file types | cores of RetroArch, the first one found is used | name of the system in the libretro cover collection
  static readonly string[][] Systems = {
    new[] { "nes fds", "mesen nestopia fceumm", "Nintendo - Nintendo Entertainment System" },
    new[] { "sfc smc", "snes9x bsnes mesen-s", "Nintendo - Super Nintendo Entertainment System" },
    new[] { "gb", "gambatte mgba sameboy", "Nintendo - Game Boy" },
    new[] { "gbc", "gambatte mgba sameboy", "Nintendo - Game Boy Color" },
    new[] { "gba", "mgba vbam gpsp", "Nintendo - Game Boy Advance" },
    new[] { "n64 z64 v64", "mupen64plus_next parallel_n64", "Nintendo - Nintendo 64" },
    new[] { "nds", "melondsds melonds desmume", "Nintendo - Nintendo DS" },
    new[] { "3ds cci cxi zcci", "citra", "Nintendo - Nintendo 3DS" },
    new[] { "gcm rvz gcz wbfs wia ciso", "dolphin", "" },
    new[] { "wua wud wux rpx", "", "Nintendo - Wii U" },
    new[] { "nsp xci", "", "" },
    new[] { "md gen smd", "genesis_plus_gx picodrive", "Sega - Mega Drive - Genesis" },
    new[] { "sms", "genesis_plus_gx picodrive", "Sega - Master System - Mark III" },
    new[] { "gg", "genesis_plus_gx", "Sega - Game Gear" },
    new[] { "gdi cdi", "flycast", "Sega - Dreamcast" },
    new[] { "pce", "mednafen_pce_fast mednafen_pce", "NEC - PC Engine - TurboGrafx 16" },
    new[] { "a26", "stella", "Atari - 2600" },
    new[] { "lnx", "handy mednafen_lynx", "Atari - Lynx" },
    new[] { "ngp ngc", "mednafen_ngp", "" },
    new[] { "ws wsc", "mednafen_wswan", "" },
    new[] { "cue m3u pbp", "swanstation mednafen_psx_hw mednafen_psx pcsx_rearmed", "Sony - PlayStation" },
    new[] { "cso", "ppsspp", "Sony - PlayStation Portable" },
    new[] { "chd iso", "", "" }      // used by many systems: only for emulators of one system
  };
  static string[] ByEnding(string file) {
    string e = Path.GetExtension(file).TrimStart('.').ToLowerInvariant();
    return e == "" ? null : Systems.FirstOrDefault(s => s[0].Split(' ').Contains(e));
  }
  static readonly Dictionary<string, string[]> packed = new Dictionary<string, string[]>();
  // Games of old consoles are often kept packed. The name of the file inside tells which console it is
  static string[] SystemOf(string file) {
    if (!file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return ByEnding(file);
    string[] r;
    string key;
    try { var i = new FileInfo(file); key = file + "|" + i.Length + "|" + i.LastWriteTimeUtc.Ticks; }
    catch (IOException) { return null; }
    lock (packed) if (packed.TryGetValue(key, out r)) return r;
    try {
      using (var raw = File.OpenRead(file))      // closed also when it is not an archive at all
      using (var z = new ZipArchive(raw))
        r = z.Entries.Count > 40 ? null : z.Entries.Select(e => ByEnding(e.Name)).FirstOrDefault(s => s != null && s[1] != "");
    } catch (Exception e) { if (!(e is IOException || e is InvalidDataException || e is UnauthorizedAccessException)) throw; }
    lock (packed) packed[key] = r;
    return r;
  }
  // How known emulators are started: full screen, and closed together with the game where they can do it
  public static string DefaultArgs(string exe) {
    string n = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
    if (n.StartsWith("retroarch")) return "-f -L \"{core}\" \"{file}\"";
    if (n.StartsWith("dolphin")) return "-b -e \"{file}\"";
    if (n.StartsWith("pcsx2") && !n.Contains("qt")) return "--nogui --fullboot --fullscreen \"{file}\"";      // before version 1.7
    if (n.StartsWith("pcsx2") || n.StartsWith("duckstation")) return "-batch -fullscreen -- \"{file}\"";
    if (n.StartsWith("ppsspp")) return "--fullscreen --pause-menu-exit \"{file}\"";
    if (n.StartsWith("rpcs3")) return "--no-gui --fullscreen \"{file}\"";
    if (n.StartsWith("cemu")) return "-f -g \"{file}\"";
    if (n.StartsWith("mgba") || n.StartsWith("melonds")) return "-f \"{file}\"";
    if (n.StartsWith("ryujinx")) return "--fullscreen \"{file}\"";
    if (n.StartsWith("xemu")) return "-dvd_path \"{file}\" -full-screen";
    if (n.StartsWith("snes9x")) return "\"{file}\" -fullscreen";
    if (n.StartsWith("mesen") && !n.StartsWith("mesen-s")) return "/fullscreen \"{file}\"";
    if (n.StartsWith("emuhawk")) return "\"{file}\" --fullscreen";
    if (n.StartsWith("simple64")) return "--nogui \"{file}\"";
    return "\"{file}\"";
  }
  // null: this emulator has nothing to open the file with
  public static string Line(Emulator e, string file) {
    string a = e.Args == "" ? DefaultArgs(e.Exe) : e.Args;
    if (!a.Contains("{file}")) a = (a + " \"{file}\"").Trim();
    if (a.Contains("{core}")) {
      var s = SystemOf(file);
      string cores = Path.Combine(Path.GetDirectoryName(e.Exe), "cores");
      string core = s == null ? null : s[1].Split(' ').Where(x => x != "").Select(x => Path.Combine(cores, x + "_libretro.dll"))
          .FirstOrDefault(File.Exists);
      if (core == null) return null;
      a = a.Replace("{core}", core);
    }
    return a.Replace("{file}", file);
  }
  // "Legend of the Lake, The (Europe) [!]" -> "The Legend of the Lake"
  public static string Title(string file) {
    string s = Regex.Replace(Path.GetFileNameWithoutExtension(file), @"\[[^\]]*\]|\([^)]*\)", " ");
    s = Regex.Replace(s.Replace('_', ' '), @"\s+", " ").Trim(' ', '-');
    var m = Regex.Match(s, @"^(.+?), (The|A|An|Der|Die|Das|Le|La|Les)\b(.*)$");
    if (m.Success) s = m.Groups[2].Value + " " + m.Groups[1].Value + m.Groups[3].Value;
    // the second disc must not look like the same game twice
    var disc = Regex.Match(Path.GetFileNameWithoutExtension(file), @"\((Disc|Disk|CD) ?0*([2-9]|[1-9]\d)\b", Rx.Any);
    if (disc.Success && s != "") s += " (" + disc.Groups[1].Value + " " + disc.Groups[2].Value + ")";
    return s == "" ? Path.GetFileNameWithoutExtension(file) : s;
  }

  // ---------- list ----------
  public static List<Emulator> All {
    get {
      return J.List(Settings.Get("emus")).Select(x => new Emulator {
        Exe = J.Way(x, "exe"), Args = J.Str(x, "args"), Folder = J.Way(x, "folder")
      }).Where(x => x.Exe != "" && x.Folder != "").ToList();
    }
  }
  public static void Save(IEnumerable<Emulator> l) {
    Settings.Set("emus", l.Select(x => (object)new Dictionary<string, object> {
      { "exe", x.Exe }, { "args", x.Args }, { "folder", x.Folder }
    }).ToArray());
  }
  // Games of PlayStation 3 are folders, the program inside is always called EBOOT.BIN
  static bool Eboot(string f) { return Path.GetFileName(f).Equals("EBOOT.BIN", StringComparison.OrdinalIgnoreCase); }
  static string Ps3(string eboot, string name) {
    string f = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(eboot)) ?? "", name);
    return File.Exists(f) ? f : null;
  }
  // PARAM.SFO: a small table of names and values
  public static string Sfo(byte[] b, string key) {
    if (b.Length < 20 || BitConverter.ToUInt32(b, 0) != 0x46535000) return "";
    int keys = BitConverter.ToInt32(b, 8), data = BitConverter.ToInt32(b, 12), n = BitConverter.ToInt32(b, 16);
    Func<int, int, string> text = (at, most) => {
      int end = at;
      while (end < b.Length && end - at < most && b[end] != 0) end++;
      return at < 0 || at >= b.Length ? "" : System.Text.Encoding.UTF8.GetString(b, at, end - at);
    };
    for (int k = 0; k < n && 36 + k * 16 <= b.Length; k++) {
      int e = 20 + k * 16;
      if (text(keys + BitConverter.ToUInt16(b, e), 64) == key)
        return Regex.Replace(text(data + BitConverter.ToInt32(b, e + 12), 512), @"\s+", " ").Trim();
    }
    return "";
  }
  static string NameOf(string f) {
    string up = Path.GetDirectoryName(f), top = Path.GetDirectoryName(up) ?? "";
    if (Eboot(f)) {
      string sfo = Ps3(f, "PARAM.SFO"), s = "";
      try { if (sfo != null) s = Sfo(File.ReadAllBytes(sfo), "TITLE"); } catch (IOException) { }
      if (s != "") return s;
      if (Path.GetFileName(top).Equals("PS3_GAME", StringComparison.OrdinalIgnoreCase)) top = Path.GetDirectoryName(top);
      return Title(top + ".x");      // the name of a folder has no ending to cut off
    }
    // An unpacked game of Wii U: Name of the game\code\program.rpx
    bool code = f.EndsWith(".rpx", StringComparison.OrdinalIgnoreCase)
        && Path.GetFileName(up).Equals("code", StringComparison.OrdinalIgnoreCase);
    return Title(code && Path.GetFileName(top) != "" ? top + ".x" : f);
  }
  static void Eboots(string d, int deep, List<string> r) {
    if (deep > 4 || r.Count > 5000) return;
    try {
      string f = Path.Combine(d, "USRDIR", "EBOOT.BIN");
      if (File.Exists(f)) { r.Add(f); return; }
      foreach (string s in Directory.GetDirectories(d)) Eboots(s, deep + 1, r);
    } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
  }
  static void Walk(string d, int deep, List<string> r) {
    if (deep > 3 || r.Count > 5000) return;
    try {
      r.AddRange(Directory.GetFiles(d).Where(f => SystemOf(f) != null));
      foreach (string s in Directory.GetDirectories(d)) Walk(s, deep + 1, r);
    } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
  }
  // A game on several discs has one list file (m3u), its discs are not separate games
  static bool Disc(string f, HashSet<string> lists) {
    if (f.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase)) return false;
    string bare = Regex.Replace(Path.GetFileNameWithoutExtension(f), @"\s*\((Disc|Disk|CD) ?\d+\).*$", "",
        Rx.Any);
    return bare != Path.GetFileNameWithoutExtension(f) && lists.Contains(bare.ToLowerInvariant());
  }
  public static List<string> Files(string folder) {
    var r = new List<string>();
    Walk(folder, 0, r);
    var lists = new HashSet<string>(r.Where(f => f.EndsWith(".m3u", StringComparison.OrdinalIgnoreCase))
        .Select(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant()));
    return r.Where(f => !Disc(f, lists)).ToList();
  }
  public IEnumerable<Game> Scan() {
    var r = new List<Game>();
    foreach (var e in All) {
      if (!File.Exists(e.Exe) || !Directory.Exists(e.Folder)) continue;
      var files = Files(e.Folder);
      if (Path.GetFileName(e.Exe).StartsWith("rpcs3", StringComparison.OrdinalIgnoreCase)) Eboots(e.Folder, 0, files);
      foreach (string f in files) {
        string a = Line(e, f);
        if (a == null) continue;
        r.Add(new Game {
          Id = "emu:" + Text.Hash(f.ToLowerInvariant()).ToString("x8") + Text.Hash("+" + f.ToLowerInvariant()).ToString("x8"),
          Store = Id, Name = NameOf(f), Exe = e.Exe, Args = a, WorkDir = Path.GetDirectoryName(e.Exe), Rom = f
        });
      }
    }
    return r.GroupBy(x => x.Id).Select(x => x.First()).ToList();
  }

  // ---------- covers ----------
  // A picture with the same name next to the game, or in a folder for covers
  public static string Beside(string rom) {
    if (Eboot(rom)) return Ps3(rom, "ICON0.PNG");
    string d = Path.GetDirectoryName(rom), n = Path.GetFileNameWithoutExtension(rom);
    foreach (string sub in new[] { "", "covers", "boxart", "images", "media" })
      foreach (string e in new[] { ".png", ".jpg", ".jpeg" }) {
        string f = Path.Combine(d, sub, n + e); if (File.Exists(f)) return f;
      }
    return null;
  }
  // The public cover collection of the RetroArch project. It knows files by their full, unchanged names
  public static string CoverUrl(string rom) {
    var s = SystemOf(rom); if (s == null || s[2] == "") return null;
    string n = Regex.Replace(Path.GetFileNameWithoutExtension(rom), "[&*/:`<>?\\\\|\"]", "_");
    return "https://raw.githubusercontent.com/libretro-thumbnails/" + s[2].Replace(' ', '_') + "/master/Named_Boxarts/"
        + Uri.EscapeDataString(n) + ".png";
  }
  // Some "pictures" there are only a line of text: the name of the same cover in another file
  public static string Same(string url, byte[] b) {
    if (b.Length > 300) return null;
    string n = System.Text.Encoding.UTF8.GetString(b).Trim();
    return n.EndsWith(".png") && n.IndexOfAny(new[] { '/', '\\', '\n' }) < 0
        ? url.Substring(0, url.LastIndexOf('/') + 1) + Uri.EscapeDataString(n) : null;
  }
  static string CoverFile(Game g) { return Path.Combine(Paths.Cache, "art", Paths.Safe(g.Id) + "_cover.png"); }
  public static string Cover(Game g) {
    string f = g.Rom == "" ? null : Beside(g.Rom) ?? CoverFile(g); return f != null && File.Exists(f) ? f : null;
  }
  public static bool Fetch(Game g) {
    if (g.Rom == "" || Cover(g) != null) return false;
    string url = CoverUrl(g.Rom), none = CoverFile(g) + ".none";
    if (url == null || !Net.Allowed || File.Exists(none) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(none)).TotalDays < 30)
      return false;
    try {
      Directory.CreateDirectory(Path.GetDirectoryName(none));
      byte[] b = Net.Bytes(url);
      string other = Same(url, b);
      if (other != null) b = Net.Bytes(other);
      if (Pictures.Good(b)) return Net.Keep(CoverFile(g), b);
      File.WriteAllText(none, "");
    }
    catch (System.Net.WebException e) { if (e.Response != null) File.WriteAllText(none, ""); }
    return false;
  }

  // ---------- settings ----------
  public static void Add(Win w) {
    Menus.OpenFile(w, L.T("emu.exe"), "*.exe", exe => Menus.AskFolder(w, L.T("emu.folder"), dir => {
      var e = new Emulator { Exe = exe, Folder = dir };
      var l = All;
      l.Add(e);
      Save(l);
      var files = Files(dir);
      int n = files.Count(f => Line(e, f) != null);
      w.Toast(files.Count > 0 && n == 0 ? L.T("emu.nocore") : L.T("emu.added", n));
    }));
  }
  public static void Menu(Win w, int k) {
    var l = All; if (k >= l.Count) return; var e = l[k];
    w.Show(Popup.Menu(e.Name, new[] {
      new Entry { Text = L.T("start.args"), Do = () => w.Show(Popup.Input(L.T("emu.args.ask"),
          e.Args == "" ? DefaultArgs(e.Exe) : e.Args, s => { e.Args = s; Save(l); w.Toast(L.T("done")); })) },
      new Entry { Text = L.T("remove"), Do = () => {
        l.RemoveAt(k);
        Save(l);
        w.Toast(L.T("emu.removed", e.Name), L.T("undo"), () => { var b = All; b.Add(e); Save(b); });
      } }
    }));
  }
}
}
