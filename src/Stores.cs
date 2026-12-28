// Game stores. Everything is read from local files and the registry, nothing is changed there.
// To support one more store: write a class with IStore and add it to Stores.All.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace YakL {

interface IStore {
  string Id { get; }
  string Name { get; }
  IEnumerable<Game> Scan();
}

static class Stores {
  public static readonly IStore[] All = {
    new SteamStore(), new EpicStore(), new GogStore(), new XboxStore(), new UbisoftStore(), new EaStore(),
    new BattleNetStore(), new RiotStore(), new RockstarStore(), new AmazonStore(), new ItchStore(), new SteamOwnStore(),
    new EmuStore(), new HeroicStore()
  };
  public static string NameOf(string id) {
    var s = All.FirstOrDefault(x => x.Id == id);
    return s != null ? s.Name : L.T(id == "folder" ? "store.folder" : id == "demo" ? "store.demo" : "store.manual");
  }
  // Short: on a cover and beside one game
  public static string Badge(string id) { return id == "steamown" ? "Steam" : NameOf(id); }
  public static bool On(string id) {
    return !Settings.Str("stores_off").Split(',').Contains(id) && (id != "heroic" || Settings.Bool("heroic"));
  }
  public static void Toggle(string id) {
    var off = Settings.Str("stores_off").Split(',').Where(x => x != "").ToList();
    if (!off.Remove(id)) off.Add(id);
    Settings.Set("stores_off", string.Join(",", off));
  }
}

// Registry reads go through here, so tests can put a fake registry instead of the real one.
// Keys are written without the root: both HKLM views and HKCU are checked.
static class Reg {
  public static Dictionary<string, Dictionary<string, string>> Fake;
  static IEnumerable<RegistryKey> Roots() {
    foreach (var h in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
      foreach (var v in new[] { RegistryView.Registry64, RegistryView.Registry32 }) {
      RegistryKey k = null; try { k = RegistryKey.OpenBaseKey(h, v); } catch { } if (k != null) yield return k;
    }
  }
  public static List<string> Subs(string key) {
    if (Fake != null)
      return Fake.Keys.Where(k => k.StartsWith(key + "\\", StringComparison.OrdinalIgnoreCase))
          .Select(k => k.Substring(key.Length + 1).Split('\\')[0]).Distinct().ToList();
    var r = new List<string>();
    foreach (var root in Roots())
      using (root) try { using (var k = root.OpenSubKey(key)) if (k != null) r.AddRange(k.GetSubKeyNames()); } catch { }
    return r.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  }
  public static string Get(string key, string value) {
    if (Fake != null) {
      Dictionary<string, string> d; string s; return Fake.TryGetValue(key, out d) && d.TryGetValue(value, out s) ? s : "";
    }
    foreach (var root in Roots())
      using (root)
        try {
          using (var k = root.OpenSubKey(key)) {
            object v = k == null ? null : k.GetValue(value); if (v != null) return v.ToString();
          }
        } catch { }
    return "";
  }
}

// Folders the stores look into. Tests point them to a sandbox.
static class Known {
  public static string ProgramData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
  public static string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
  public static string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  public static List<string> Drives;
  public static List<string> FixedDrives() { return List(DriveType.Fixed); }
  // For choosing by hand: also USB sticks and network drives. A network drive may answer slowly
  public static List<string> AllDrives() { return List(DriveType.Fixed, DriveType.Removable, DriveType.Network); }
  static List<string> List(params DriveType[] kinds) {
    if (Drives != null) return Drives;
    var r = new List<string>();
    foreach (var d in DriveInfo.GetDrives())
      try { if (kinds.Contains(d.DriveType) && d.IsReady) r.Add(d.RootDirectory.FullName); } catch { }
    return r;
  }
  public static string Full(string p) {
    try {
      if (string.IsNullOrWhiteSpace(p)) return "";
      p = p.Trim().Trim('"').Replace('/', '\\'); if (p.Length == 2 && p[1] == ':') p += "\\";      // "D:" alone means the current folder of that disk
      if (!Regex.IsMatch(p, @"^([A-Za-z]:\\|\\\\)")) return "";      // a part of a path would mean some place beside the launcher
      string r = Path.GetFullPath(p).TrimEnd('\\');
      return r.EndsWith(":") ? r + "\\" : r;
    } catch { return ""; }
  }
}

// Valve's text format: "key" "value" and "key" { ... }
static class Vdf {
  public static Dictionary<string, object> Parse(string s) { int i = 0; return Block(s, ref i, 0); }
  static Dictionary<string, object> Block(string s, ref int i, int depth) {
    var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase); string key = null;
    while (i < s.Length) {
      char c = s[i];
      if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; }
      else if (c == '}') { i++; return d; }
      else if (c == '{') {
        i++;
        if (depth > 60) throw new InvalidDataException("vdf is too deep");
        var b = Block(s, ref i, depth + 1);
        if (key != null) d[key] = b;
        key = null;
      }
      else if (c == '"') {
        var t = new StringBuilder(); i++;
        while (i < s.Length && s[i] != '"') {
          if (s[i] == '\\' && i + 1 < s.Length) {
            i++; t.Append(s[i] == 'n' ? '\n' : s[i] == 't' ? '\t' : s[i]);
          } else t.Append(s[i]);
          i++;
        }
        i++; if (key == null) key = t.ToString(); else { d[key] = t.ToString(); key = null; }
      } else i++;
    }
    return d;
  }
}

class SteamStore : IStore {
  public string Id { get { return "steam"; } }
  public string Name { get { return "Steam"; } }
  public static string Root {
    get {
      string p = Reg.Get(@"SOFTWARE\Valve\Steam", "SteamPath");
      if (p == "") p = Reg.Get(@"SOFTWARE\Valve\Steam", "InstallPath");
      return Known.Full(p);
    }
  }
  // Sold on Steam as games, but they are programs. They work in the background, so they must not count as a running game
  static readonly HashSet<string> Programs = new HashSet<string> {
    "431960", "993090", "365670", "629520", "1905180", "431730", "280680", "404790", "1118310", "388080", "223850", "1173510",
    "227260"      // Wallpaper Engine, Lossless Scaling, Blender, Soundpad, OBS, Aseprite, Krita, Godot, RetroArch...
  };
  public static bool IsProgram(string id) { return Programs.Contains(id); }
  static List<string> users = new List<string>();
  static DateTime usersAt = DateTime.MinValue;
  // Every Steam account that has been used on this PC has a folder
  public static List<string> Users() {
    if ((DateTime.UtcNow - usersAt).TotalSeconds < 60) return users;
    string d = Root == "" ? "" : Path.Combine(Root, "userdata");
    try { users = d != "" && Directory.Exists(d) ? Directory.GetDirectories(d).ToList() : new List<string>(); }
    catch (Exception e) { Log.Error("steam users", e); }
    usersAt = DateTime.UtcNow;
    return users;
  }
  public static void Forget() { usersAt = DateTime.MinValue; }
  // Pictures the player has chosen in Steam itself. kind: cover, hero, logo
  public static string Grid(string id, string kind) {
    if (id == "") return null;
    foreach (string u in Users())
      foreach (string e in new[] { ".png", ".jpg", ".jpeg" }) {
        string f = Path.Combine(u, @"config\grid", id + (kind == "cover" ? "p" : "_" + kind) + e);
        if (File.Exists(f)) return f;
      }
    return null;
  }
  // Runtimes, tools and soundtracks are not games
  static readonly Regex NotGame = new Regex(@"^(Steamworks Common|Proton |Steam Linux Runtime|SteamVR|Steam Controller Configs)|\b(Soundtrack|Dedicated Server|OST)$", Rx.Any);
  public static List<string> Libraries(string root) {
    var r = new List<string>(); if (root == "" || !Directory.Exists(root)) return r; r.Add(root);
    string f = Path.Combine(root, @"steamapps\libraryfolders.vdf");
    if (File.Exists(f)) {
      var top = Vdf.Parse(File.ReadAllText(f, Encoding.UTF8)).Values.OfType<Dictionary<string, object>>().FirstOrDefault();
      if (top != null)
        foreach (var x in top.Values) {
          string p = x is string ? (string)x : J.Str(x, "path"); if (p.Contains(":") || p.StartsWith(@"\\")) r.Add(Known.Full(p));
        }
    }
    return r.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  }
  // 4: fully installed. During an update that mark may be missing, but the game was whole before and keeps its place.
  // 1: uninstalled. While a game is downloaded for the first time its size, build and date are still zero
  public static bool Whole(object d) {
    long f = J.Num(d, "StateFlags");
    return (f & 4) != 0 || (f & 1) == 0 && (f & 1026) != 0 && J.Num(d, "LastUpdated") > 0 && J.Num(d, "SizeOnDisk") > 0
        && J.Num(d, "buildid") > 0;
  }
  public IEnumerable<Game> Scan() {
    string root = Root; var r = new List<Game>(); if (root == "") return r; var times = Times(root);
    foreach (string lib in Libraries(root)) {
      string apps = Path.Combine(lib, "steamapps"); if (!Directory.Exists(apps)) continue;
      foreach (string f in Directory.GetFiles(apps, "appmanifest_*.acf")) try {
        var d = J.Get(Vdf.Parse(File.ReadAllText(f, Encoding.UTF8)), "AppState");
        string id = J.Str(d, "appid"), name = J.Str(d, "name"), dir = J.Str(d, "installdir");
        if (id == "" || name == "" || dir == "" || NotGame.IsMatch(name)) continue;
        if (!Whole(d)) continue;
        var g = new Game {
          Id = "steam:" + id, Store = Id, Name = name, SteamId = id, Dir = Path.Combine(apps, "common", dir),
          Uri = "steam://rungameid/" + id, Size = J.Num(d, "SizeOnDisk"), IsApp = Programs.Contains(id)
        };
        long[] t; if (times.TryGetValue(id, out t)) { g.StoreSeconds = t[0] * 60; g.StoreLast = t[1]; }
        r.Add(g);
      } catch (Exception e) { Log.Error("steam " + Path.GetFileName(f), e); }
    }
    return r.GroupBy(x => x.Id).Select(x => x.First()).ToList();
  }
  // Hours and last start, from Steam's own local file. Several accounts on one PC: the most recent numbers win
  public static Dictionary<string, long[]> Times(string root) {
    var r = new Dictionary<string, long[]>();
    string users = Path.Combine(root, "userdata");
    if (!Directory.Exists(users)) return r;
    foreach (string u in Directory.GetDirectories(users)) try {
      string f = Path.Combine(u, @"config\localconfig.vdf"); if (!File.Exists(f)) continue;
      var a = J.Get(Vdf.Parse(File.ReadAllText(f, Encoding.UTF8)), "UserLocalConfigStore", "Software", "Valve", "Steam",
          "apps") as Dictionary<string, object>;
      if (a == null) continue;
      foreach (var x in a) {
        long last = J.Num(x.Value, "LastPlayed"), min = J.Num(x.Value, "Playtime");
        long[] had;
        if (!r.TryGetValue(x.Key, out had) || last > had[1]) r[x.Key] = new[] { min, last };
      }
    } catch (Exception e) { Log.Error("steam hours", e); }
    return r;
  }
}

// Games and programs that the player has added to Steam by hand ("Add a non-Steam game")
class SteamOwnStore : IStore {
  public string Id { get { return "steamown"; } }
  public string Name { get { return L.T("store.steamown"); } }
  public IEnumerable<Game> Scan() {
    var r = new List<Game>();
    SteamStore.Forget();
    foreach (string u in SteamStore.Users()) {
      string f = Path.Combine(u, @"config\shortcuts.vdf");
      if (File.Exists(f)) try { r.AddRange(Read(File.ReadAllBytes(f))); } catch (Exception e) { Log.Error("steam shortcuts", e); }
    }
    return r.GroupBy(x => x.Id).Select(x => x.First()).ToList();
  }
  static string Str(Bin x, string k) { var v = x[k]; return v == null ? "" : v.Str.Trim(); }
  public static List<Game> Read(byte[] b) {
    var r = new List<Game>();
    var all = Bin.Read(b)["shortcuts"];
    if (all == null || all.Kids == null) return r;
    foreach (var x in all.Kids) {
      ulong id = x["appid"] == null ? 0 : (ulong)(x["appid"].Num & 0xFFFFFFFF);
      string name = Str(x, "AppName"), exe = Known.Full(Str(x, "Exe")), dir = Known.Full(Str(x, "StartDir"));
      if (id == 0 || name == "" || Str(x, "IsHidden") == "1") continue;
      if (string.Equals(exe, Paths.Exe, StringComparison.OrdinalIgnoreCase)) continue;      // this launcher itself
      if (dir == "" && exe != "") dir = Known.Full(Path.GetDirectoryName(exe));
      r.Add(new Game {
        Id = "steamown:" + id, Store = "steamown", Name = name, Exe = exe, Dir = Folders.Shared(dir) ? "" : dir,
        // Steam's own number for such games: the short one in the upper half, a sign of a shortcut in the lower
        Uri = "steam://rungameid/" + (id << 32 | 0x02000000), StoreLast = x["LastPlayTime"] == null ? 0 : x["LastPlayTime"].Num
      });
    }
    return r;
  }
}

class EpicStore : IStore {
  public string Id { get { return "epic"; } }
  public string Name { get { return "Epic Games"; } }
  // Unreal Engine, its plugins and DLC are not games. Some games do not have "games" among their categories
  static bool IsGame(string app, List<string> cats) {
    if (app.StartsWith("UE_") || cats.Any(x => Regex.IsMatch(x, "^(engines|plugins|projects|assets)"))) return false;
    if (cats.Contains("addons") && !cats.Contains("addons/launchable")) return false;
    return cats.Contains("games") || !cats.Contains("software");
  }
  public IEnumerable<Game> Scan() {
    var r = Old();
    // The new program of Epic keeps its own list
    try {
      foreach (var g in EpicMore.Installed()) if (r.All(x => x.Id != g.Id)) r.Add(g);
    } catch (Exception e) { Log.Error("epic, the new program", e); }
    return r;
  }
  static List<Game> Old() {
    var r = new List<Game>();
    string dir = Path.Combine(Known.ProgramData, @"Epic\EpicGamesLauncher\Data\Manifests");
    if (!Directory.Exists(dir)) return r;
    // A game that was moved can leave an old record behind. This list knows where it is now
    var places = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (object o in J.List(J.Load(Path.Combine(Known.ProgramData, @"Epic\UnrealEngineLauncher\LauncherInstalled.dat")),
        "InstallationList")) places[J.Str(o, "AppName")] = Known.Full(J.Str(o, "InstallLocation"));
    foreach (string f in Directory.GetFiles(dir, "*.item")) try {
      object d = J.Parse(File.ReadAllText(f, Encoding.UTF8));
      string app = J.Str(d, "AppName"), name = J.Str(d, "DisplayName"), at = Known.Full(J.Str(d, "InstallLocation"));
      var cats = J.List(d, "AppCategories").Select(Convert.ToString).ToList();
      if (app == "" || name == "" || J.Bool(d, "bIsIncompleteInstall") || !IsGame(app, cats)) continue;
      string now;
      if (!Directory.Exists(at) && places.TryGetValue(app, out now)) at = now;
      if (at == "" || !Directory.Exists(at)) continue;
      string main = J.Str(d, "MainGameAppName"); if (main != "" && main != app && !cats.Contains("addons/launchable")) continue;
      string ns = J.Str(d, "CatalogNamespace"), item = J.Str(d, "CatalogItemId"), full = ns != "" && item != "" ? ns + "%3A"
          + item + "%3A" + app : app, exe = J.Str(d, "LaunchExecutable");
      r.Add(new Game {
        Id = "epic:" + app, Store = "epic", Name = name, Dir = at, Exe = exe == "" ? "" : Known.Full(Path.Combine(at, exe)),
        Uri = "com.epicgames.launcher://apps/" + full + "?action=launch&silent=true"
      });
    } catch (Exception e) { Log.Error("epic " + Path.GetFileName(f), e); }
    Func<Game, bool> right = g => places.ContainsKey(g.Id.Substring(5))
        && places[g.Id.Substring(5)].Equals(g.Dir, StringComparison.OrdinalIgnoreCase);
    return r.GroupBy(g => g.Id).Select(g => g.FirstOrDefault(right) ?? g.First()).ToList();
  }
}

class GogStore : IStore {
  public string Id { get { return "gog"; } }
  public string Name { get { return "GOG"; } }
  public IEnumerable<Game> Scan() {
    const string key = @"SOFTWARE\GOG.com\Games"; var r = new List<Game>();
    foreach (string id in Reg.Subs(key)) {
      string k = key + "\\" + id, name = Reg.Get(k, "gameName"), dir = Known.Full(Reg.Get(k, "path")),
          exe = Known.Full(Reg.Get(k, "exe"));
      if (name == "" || Reg.Get(k, "dependsOn") != "" || !File.Exists(exe)) continue;
      r.Add(new Game {
        Id = "gog:" + id, Store = Id, Name = name, Dir = dir == "" ? Path.GetDirectoryName(exe) : dir, Exe = exe,
        Args = Reg.Get(k, "launchParam"), WorkDir = Known.Full(Reg.Get(k, "workingDir"))
      });
    }
    if (r.Count > 0) Times(r);
    return r;
  }
  // The time in games, counted by GOG Galaxy
  static void Times(List<Game> games) {
    foreach (var x in Lite.Rows(Path.Combine(Known.ProgramData, @"GOG.com\Galaxy\storage\galaxy-2.0.db"), "SELECT GameTimes.releaseKey"
        + " AS k, minutesInGame AS m, lastPlayedDate AS d FROM GameTimes LEFT JOIN LastPlayedDates"
        + " ON LastPlayedDates.gameReleaseKey = GameTimes.releaseKey WHERE GameTimes.releaseKey LIKE 'gog%'", 60)) {
      var g = games.FirstOrDefault(y => "gog_" + y.Id.Substring(4) == Lite.Of(x, "k"));
      long min;
      DateTime at;
      if (g == null) continue;
      if (long.TryParse(Lite.Of(x, "m"), out min)) g.StoreSeconds = Math.Max(g.StoreSeconds, min * 60);
      const DateTimeStyles utc = DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal;
      if (DateTime.TryParse(Lite.Of(x, "d"), CultureInfo.InvariantCulture, utc, out at) && at.Year > 2000)
        g.StoreLast = Math.Max(g.StoreLast, Library.Unix(at));
    }
  }
}

// Game Pass and Microsoft Store games live in <drive>\XboxGames, or where the .GamingRoot file says
class XboxStore : IStore {
  public string Id { get { return "xbox"; } }
  public string Name { get { return "Xbox"; } }
  static IEnumerable<string> Folders() {
    foreach (string d in Known.FixedDrives()) {
      yield return Path.Combine(d, "XboxGames"); string custom = null;
      try { string f = Path.Combine(d, ".GamingRoot"); if (File.Exists(f)) custom = RootFrom(File.ReadAllBytes(f)); } catch { }
      if (!string.IsNullOrEmpty(custom)) yield return Path.Combine(d, custom);
    }
  }
  // "RGBX", a 4-byte count, then a UTF-16 path ending with zero
  public static string RootFrom(byte[] b) {
    if (b.Length < 10 || Encoding.ASCII.GetString(b, 0, 4) != "RGBX") return null;
    return Encoding.Unicode.GetString(b, 8, (b.Length - 8) / 2 * 2).Split('\0')[0].TrimStart('\\');
  }
  // Package family name = name + "_" + the publisher's hash, the same rule Windows uses
  public static string Family(string name, string publisher) {
    byte[] h;
    using (var s = SHA256.Create()) h = s.ComputeHash(Encoding.Unicode.GetBytes(publisher));
    const string abc = "0123456789abcdefghjkmnpqrstvwxyz";
    string bits = string.Concat(h.Take(8).Select(x => Convert.ToString(x, 2).PadLeft(8, '0'))) + "0"; var r = new StringBuilder();
    for (int i = 0; i < 65; i += 5) r.Append(abc[Convert.ToInt32(bits.Substring(i, 5), 2)]);
    return name + "_" + r;
  }
  public IEnumerable<Game> Scan() {
    var r = new List<Game>();
    foreach (string root in Folders().Distinct(StringComparer.OrdinalIgnoreCase))
      if (Directory.Exists(root)) foreach (string d in Directory.GetDirectories(root)) try {
      string c = Path.Combine(d, "Content"), f = Path.Combine(c, "MicrosoftGame.config"); if (!File.Exists(f)) continue;
      var x = new XmlDocument { XmlResolver = null };
      x.Load(f);
      var id = x.SelectSingleNode("//*[local-name()='Identity']") as XmlElement;
      if (id == null) continue;
      var sv = x.SelectSingleNode("//*[local-name()='ShellVisuals']") as XmlElement;
      string shown = sv == null ? "" : sv.GetAttribute("DefaultDisplayName");
      if (shown == "" || shown.StartsWith("ms-resource")) shown = Path.GetFileName(d);
      var ex = x.SelectSingleNode("//*[local-name()='Executable']") as XmlElement;
      string app = ex == null || ex.GetAttribute("Id") == "" ? "Game" : ex.GetAttribute("Id"), exe = ex == null ? ""
          : ex.GetAttribute("Name");
      string pfn = Family(id.GetAttribute("Name"), id.GetAttribute("Publisher"));
      r.Add(new Game {
        Id = "xbox:" + id.GetAttribute("Name"), Store = Id, Name = shown, Dir = c, Exe = exe == "" ? ""
        : Known.Full(Path.Combine(c, exe)), Uri = "shell:AppsFolder\\" + pfn + "!" + app
      });
    } catch (Exception e) { Log.Error("xbox " + Path.GetFileName(d), e); }
    return r;
  }
}

class UbisoftStore : IStore {
  public string Id { get { return "ubisoft"; } }
  public string Name { get { return "Ubisoft Connect"; } }
  public IEnumerable<Game> Scan() {
    const string key = @"SOFTWARE\Ubisoft\Launcher\Installs"; var r = new List<Game>();
    foreach (string id in Reg.Subs(key)) {
      string dir = Known.Full(Reg.Get(key + "\\" + id, "InstallDir")); if (dir == "" || !Directory.Exists(dir)) continue;
      string name = Reg.Get(Uninstall.Key + "\\Uplay Install " + id, "DisplayName"); if (name == "") name = Path.GetFileName(dir);
      r.Add(new Game { Id = "ubisoft:" + id, Store = Id, Name = name, Dir = dir, Uri = "uplay://launch/" + id + "/0" });
    }
    return r;
  }
}

class EaStore : IStore {
  public string Id { get { return "ea"; } }
  public string Name { get { return "EA app"; } }
  // The installer leaves a description of the game, with its programs: "[registry key]Game.exe"
  static string ExeOf(string dir) {
    string f = Path.Combine(dir, @"__Installer\installerdata.xml");
    if (!File.Exists(f)) return null;
    try {
      var x = new XmlDocument { XmlResolver = null };
      x.Load(f);
      foreach (XmlNode l in x.SelectNodes("//*[local-name()='launcher']")) {
        var trial = l.SelectSingleNode("*[local-name()='trial']");
        var path = l.SelectSingleNode("*[local-name()='filePath']");
        if (path == null || trial != null && trial.InnerText.Trim() == "1") continue;
        string part = Regex.Replace(path.InnerText.Trim(), @"^\[[^\]]*\]", "").TrimStart('\\', '/');
        string exe = Known.Full(Path.Combine(dir, part));
        if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Folders.Under(exe, dir) && File.Exists(exe)) return exe;
      }
    } catch (Exception e) { Log.Error("ea " + Path.GetFileName(dir), e); }
    return null;
  }
  public IEnumerable<Game> Scan() {
    var r = new List<Game>();
    Action<string, string, string> add = (id, name, dir) => {
      if (dir == "" || !Directory.Exists(dir)) return;
      string exe = ExeOf(dir) ?? Folders.GuessExe(dir);
      if (exe == null) return;      // the game itself starts the EA app when it needs it
      r.Add(new Game { Id = "ea:" + id, Store = Id, Name = name == "" ? id : name, Dir = dir, Exe = exe });
    };
    foreach (string key in new[] { @"SOFTWARE\EA Games", @"SOFTWARE\Electronic Arts" }) foreach (string id in Reg.Subs(key))
      add(id, Reg.Get(key + "\\" + id, "DisplayName"), Known.Full(Reg.Get(key + "\\" + id, "Install Dir")));
    // Games of other studios have other keys, but all are removed by the same EA installer
    foreach (string k in Uninstall.Keys((n, u) => u.IndexOf("EAInstaller", StringComparison.OrdinalIgnoreCase) >= 0)) {
      string at = Uninstall.Key + "\\" + k, name = Reg.Get(at, "DisplayName");
      if (name != "") add(Text.Norm(name), name, Known.Full(Reg.Get(at, "InstallLocation")));
    }
    return r.GroupBy(g => g.Dir.ToLowerInvariant()).Select(g => g.First()).ToList();
  }
}

// Programs from "Installed apps" that belong to one publisher
static class Uninstall {
  public const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
  public static IEnumerable<string> Keys(Func<string, string, bool> fits) {
    return Reg.Subs(Key).Where(k => fits(k, Reg.Get(Key + "\\" + k, "UninstallString")));
  }
}

class RiotStore : IStore {
  public string Id { get { return "riot"; } }
  public string Name { get { return "Riot Games"; } }
  static readonly Dictionary<string, string> Names = new Dictionary<string, string> { {
    "league_of_legends", "League of Legends"
  }, { "valorant", "VALORANT" }, { "bacon", "Legends of Runeterra" }, { "lion", "2XKO" } };
  public IEnumerable<Game> Scan() {
    var r = new List<Game>();
    string root = Path.Combine(Known.ProgramData, "Riot Games"), f = Path.Combine(root, "RiotClientInstalls.json"),
        meta = Path.Combine(root, "Metadata");
    if (!File.Exists(f) || !Directory.Exists(meta)) return r;
    object d = null;
    try { d = J.Parse(File.ReadAllText(f, Encoding.UTF8)); } catch (Exception e) { Log.Error("riot", e); return r; }
    string client = Known.Full(J.Str(d, "rc_default"));
    if (client == "") client = Known.Full(J.Str(d, "rc_live"));
    if (!File.Exists(client)) return r;
    foreach (string m in Directory.GetDirectories(meta, "*.live")) {
      string id = Path.GetFileName(m), product = id.Substring(0, id.Length - 5), name;
      if (!Names.TryGetValue(product, out name)) continue;
      string y = Path.Combine(m, id + ".product_settings.yaml"); if (!File.Exists(y)) continue;
      string dir = Known.Full(Regex.Match(File.ReadAllText(y), "product_install_full_path:\\s*\"?([^\"\\r\\n]+)")
          .Groups[1].Value);
      if (!Directory.Exists(dir)) continue;
      r.Add(new Game {
        Id = "riot:" + product, Store = Id, Name = name, Dir = dir, Exe = client, Args = "--launch-product=" + product
        + " --launch-patchline=live"
      });
    }
    return r;
  }
}

class RockstarStore : IStore {
  public string Id { get { return "rockstar"; } }
  public string Name { get { return "Rockstar Games"; } }
  static readonly string[] Programs = {
    "PlayGTAV.exe", "RDR2.exe", "RDR.exe", "GTAIV.exe", "MaxPayne3.exe", "LANoire.exe", "LANoireVR.exe", "Bully.exe", "gta_sa.exe",
    "gta-vc.exe", "gta3.exe", @"Gameface\Binaries\Win64\SanAndreas.exe", @"Gameface\Binaries\Win64\ViceCity.exe",
    @"Gameface\Binaries\Win64\LibertyCity.exe"
  };
  public IEnumerable<Game> Scan() {
    const string key = @"SOFTWARE\Rockstar Games"; var r = new List<Game>();
    Action<string, string> add = (name, dir) => {
      if (name == "" || Regex.IsMatch(name, "Launcher|Social Club", Rx.Any)) return;
      if (dir == "" || !Directory.Exists(dir)) return;
      if (r.Any(g => g.Dir.Equals(dir, StringComparison.OrdinalIgnoreCase))) return;
      string exe = Programs.Select(x => Path.Combine(dir, x)).FirstOrDefault(File.Exists) ?? Folders.GuessExe(dir);
      if (exe != null) r.Add(new Game { Id = "rockstar:" + Text.Norm(name), Store = Id, Name = name, Dir = dir, Exe = exe });
    };
    foreach (string n in Reg.Subs(key)) add(n, Known.Full(Reg.Get(key + "\\" + n, "InstallFolder")));
    foreach (string k in Uninstall.Keys((n, u) => Regex.IsMatch(u, @"Rockstar Games.+uninstall=\w", Rx.Any)))
      add(Reg.Get(Uninstall.Key + "\\" + k, "DisplayName"), Known.Full(Reg.Get(Uninstall.Key + "\\" + k, "InstallLocation")));
    return r;
  }
}

class AmazonStore : IStore {
  public string Id { get { return "amazon"; } }
  public string Name { get { return "Amazon Games"; } }
  public IEnumerable<Game> Scan() {
    var r = new List<Game>();
    Action<string, string, string> add = (id, name, dir) => {
      if (!Regex.IsMatch(id, @"^[\w.-]+$") || name == "" || !Directory.Exists(dir) || r.Any(g => g.Id == "amazon:" + id)) return;
      r.Add(new Game { Id = "amazon:" + id, Store = Id, Name = name, Dir = dir, Uri = "amazon-games://play/" + id });
    };
    foreach (var x in Lite.Rows(Path.Combine(Known.Local, @"Amazon Games\Data\Games\Sql\GameInstallInfo.sqlite"),
        "SELECT * FROM DbSet WHERE Installed = 1"))
      add(Lite.Of(x, "Id"), Lite.Of(x, "ProductTitle").Trim(), Known.Full(Lite.Of(x, "InstallDirectory")));
    foreach (string k in Uninstall.Keys((n, u) => u.IndexOf("Amazon Game Remover.exe",
        StringComparison.OrdinalIgnoreCase) >= 0)) {
      string at = Uninstall.Key + "\\" + k, dir = Known.Full(Reg.Get(at, "InstallLocation")), name = Reg.Get(at, "DisplayName"),
          id = Regex.Match(Reg.Get(at, "UninstallString"), @"-p\s+""?([\w.-]+)").Groups[1].Value;
      add(id, name, dir);
    }
    return r;
  }
}

class ItchStore : IStore {
  public string Id { get { return "itch"; } }
  public string Name { get { return "itch.io"; } }
  // The program that the itch app itself has found for the game
  static string ExeOf(string dir, string verdict) {
    if (verdict == "") return null;
    foreach (object c in J.List(J.Parse(verdict), "candidates")) {
      string exe = Known.Full(Path.Combine(dir, J.Str(c, "path")));
      if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Folders.Under(exe, dir) && File.Exists(exe)) return exe;
    }
    return null;
  }
  // Its own database knows the games in every folder that was chosen in the app, and the time in them
  static IEnumerable<Game> FromBase() {
    var r = new List<Game>();
    foreach (var x in Lite.Rows(Path.Combine(Known.AppData, @"itch\db\butler.db"), "SELECT caves.*, install_locations.path AS at_path,"
        + " games.title AS g_title, games.classification AS g_kind FROM caves LEFT JOIN install_locations"
        + " ON install_locations.id = caves.install_location_id LEFT JOIN games ON games.id = caves.game_id")) try {
      string dir = Lite.Of(x, "custom_install_folder"), kind = Lite.Of(x, "g_kind"), name = Lite.Of(x, "g_title").Trim();
      if (dir == "" && Lite.Of(x, "at_path") != "") dir = Path.Combine(Lite.Of(x, "at_path"), Lite.Of(x, "install_folder_name"));
      dir = Known.Full(dir);
      if (dir == "" || !Directory.Exists(dir) || kind != "" && kind != "game") continue;
      string exe = ExeOf(dir, Lite.Of(x, "verdict")) ?? Folders.GuessExe(dir), id = Lite.Of(x, "game_id");
      long sec;
      long.TryParse(Lite.Of(x, "seconds_run"), out sec);
      if (exe == null || id == "" || r.Any(g => g.Id == "itch:" + id)) continue;
      r.Add(new Game {
        Id = "itch:" + id, Store = "itch", Name = name == "" ? Path.GetFileName(dir) : name, Dir = dir, Exe = exe,
        StoreSeconds = sec
      });
    } catch (Exception e) { Log.Error("itch database", e); }
    return r;
  }
  public IEnumerable<Game> Scan() {
    var r = FromBase().ToList();
    string root = Path.Combine(Known.AppData, @"itch\apps");
    if (!Directory.Exists(root)) return r;
    foreach (string d in Directory.GetDirectories(root)) try {
      if (r.Any(g => g.Dir.Equals(d, StringComparison.OrdinalIgnoreCase))) continue;
      string f = Path.Combine(d, @".itch\receipt.json.gz");
      if (!File.Exists(f)) continue;
      object o;
      using (var z = new GZipStream(File.OpenRead(f), CompressionMode.Decompress))
        using (var s = new StreamReader(z, Encoding.UTF8)) o = J.Parse(s.ReadToEnd());
      string name = J.Str(o, "game", "title"), id = J.Str(o, "game", "id"), kind = J.Str(o, "game", "classification"),
          exe = Folders.GuessExe(d);
      if (exe == null || kind != "" && kind != "game") continue;
      r.Add(new Game {
        Id = "itch:" + (id == "" ? Text.Norm(Path.GetFileName(d)) : id), Store = Id, Name = name == "" ? Path.GetFileName(d)
        : name, Dir = d, Exe = exe
      });
    } catch (Exception e) { Log.Error("itch " + Path.GetFileName(d), e); }
    return r.GroupBy(g => g.Id).Select(g => g.First()).ToList();
  }
}

// Games of Epic, GOG, Amazon, Zoom and itch.io installed by Heroic, and games added to Heroic by hand
class HeroicStore : IStore {
  public string Id { get { return "heroic"; } }
  public string Name { get { return "Heroic"; } }
  static string At(string f) { return Path.Combine(Known.AppData, "heroic", f); }
  static Dictionary<string, string> Titles(string file, string list) {
    var r = new Dictionary<string, string>();
    foreach (object o in J.List(J.Load(At(file)), list)) r[J.Str(o, "app_name")] = J.Str(o, "title").Trim();
    return r;
  }
  public IEnumerable<Game> Scan() {
    var r = new List<Game>();
    if (!Directory.Exists(At(""))) return r;
    Action<string, string, string, string> add = (runner, id, name, dir) => {
      dir = Known.Full(dir);
      if (!Regex.IsMatch(id, @"^[\w.-]+$") || string.IsNullOrEmpty(name) || dir == "" || !Directory.Exists(dir)) return;
      r.Add(new Game {
        Id = "heroic:" + runner + ":" + id, Store = Id, Name = name, Dir = Folders.Shared(dir) ? "" : dir,
        Uri = "heroic://launch/" + runner + "/" + id
      });
    };
    var epic = J.Load(At(@"legendaryConfig\legendary\installed.json")) as Dictionary<string, object>;
    if (epic != null)
      foreach (var x in epic)
        if (!J.Bool(x.Value, "is_dlc")) add("legendary", x.Key, J.Str(x.Value, "title").Trim(), J.Str(x.Value, "install_path"));
    string name_;
    foreach (string shop in new[] { "gog", "zoom" }) {
      var names = Titles(@"store_cache\" + shop + "_library.json", "games");
      foreach (object o in J.List(J.Load(At(shop + @"_store\installed.json")), "installed"))
        if (!J.Bool(o, "is_dlc") && names.TryGetValue(J.Str(o, "appName"), out name_))
          add(shop, J.Str(o, "appName"), name_, J.Str(o, "install_path"));
    }
    foreach (object o in J.List(J.Load(At(@"store_cache\itchio_library.json")), "library"))
      if (J.Bool(o, "is_installed"))
        add("itchio", J.Str(o, "app_name"), J.Str(o, "title").Trim(), J.Str(o, "install", "install_path"));
    var amazon = Titles(@"store_cache\nile_library.json", "library");
    foreach (object o in J.List(J.Load(At(@"nile_config\nile\installed.json"))))
      if (amazon.TryGetValue(J.Str(o, "id"), out name_)) add("nile", J.Str(o, "id"), name_, J.Str(o, "path"));
    foreach (object o in J.List(J.Load(At(@"sideload_apps\library.json")), "games")) {
      string exe = Known.Full(J.Str(o, "install", "executable"));
      if (exe != "" && File.Exists(exe))
        add("sideload", J.Str(o, "app_name"), J.Str(o, "title").Trim(), Path.GetDirectoryName(exe));
    }
    return r;
  }
}

// Games that no store knows about: every subfolder of a chosen folder is one game
static class Folders {
  // Programs that report crashes. Not every "crash": there are Crash Bandicoot and Crashlands
  public const string Crasher = @"crash[ _.-]?(handl|report|rpt|pad|send|dump|catch|serv|monit|upload|mail|msg|message|dialog|client|log|proxy|helper|collect|submit|process|svc|diag|info)|(unity|ue\d|unreal)crash|^crash(\.exe)?$";
  // Small programs that live beside a game and are not the game. "Spaceflight" has "cef" inside and is a game
  public static readonly Regex Tool = new Regex(Crasher + @"|unins\d|uninst|redist|setup|helper|webview|(^|[^a-z])cef|cef(sharp|process|subprocess)|bugsplat|bssndrpt", Rx.Any);
  // Compared with whole words of a file name, so "Reinstallation" or "Toolsmith" stay games
  static readonly Regex Bad = new Regex(Crasher + @"|unins|redist|^setup|setup$|^install|installer|dotnet|^vc_|vcredist|dxweb|dxsetup|prereq|helper|bugreport|errorreport|sendrpt|update|^config|settings|editor|server|benchmark|^cef|webview|touchup|cleanup|quicksfv|^7z|language|ffmpeg|^oalinst|physx|easyanticheat|battleye|^be_?service|python|^node$|^java", Rx.Any);
  static readonly Regex BadDir = new Regex(@"redist|directx|dotnet|prereq|^support$|^tools$|^_?installer$|streamingassets|plugins|thirdparty|easyanticheat|battleye|^jre$|^python|^mods?$|" + Crasher, Rx.Any);
  static readonly Regex Never = new Regex(@"unins|redist|^setup|setup$|installer|^dotnet|dxsetup|prereq|easyanticheat|battleye", Rx.Any);
  static void Walk(string d, int depth, List<string> o) {
    if (depth > 5 || o.Count > 400) return;
    try {
      o.AddRange(Directory.GetFiles(d, "*.exe"));
      foreach (string s in Directory.GetDirectories(d)) if (!BadDir.IsMatch(Path.GetFileName(s))) Walk(s, depth + 1, o);
    } catch { }
  }
  public static string GuessExe(string dir) {
    if (Path.GetPathRoot(dir) == dir) return null;      // a whole disk is not a game
    var l = new List<string>(); Walk(dir, 0, l); string folder = Text.Norm(Path.GetFileName(dir.TrimEnd('\\')));
    var good = l.Where(x => !Bad.IsMatch(Path.GetFileNameWithoutExtension(x))).ToList();
    // "Server Simulator" with ServerSimulator.exe: a word of a service program, but the whole name is that of the folder
    if (good.Count == 0)
      good = l.Where(x => {
        string bare = Path.GetFileNameWithoutExtension(x), n = Text.Norm(bare);
        return n.Length > 5 && !Never.IsMatch(bare) && (folder.StartsWith(n) || n.StartsWith(folder) && folder.Length > 5);
      }).ToList();
    return good.OrderByDescending(x => Score(x, dir, folder)).ThenBy(x => x.Length).FirstOrDefault();
  }
  static double Score(string x, string dir, string folder) {
    string bare = Path.GetFileNameWithoutExtension(x), n = Text.Norm(bare);
    int depth = x.Substring(dir.Length).Count(c => c == '\\') - 1;
    double s = 0;
    try { s = Math.Min(new FileInfo(x).Length / 1048576.0, 170) / 2; } catch { }
    if (n.Length > 2 && (folder.Contains(n) || n.Contains(folder))) s += 100;
    if (depth == 0) s += 90; s -= depth * 12;
    if (Directory.Exists(Path.Combine(Path.GetDirectoryName(x), bare + "_Data"))) s += 150;      // Unity
    if (Regex.IsMatch(bare, @"-(Win64|WinGDK)-Shipping$", Rx.Any)) s += 40;      // Unreal
    if (n.Contains("launcher")) s -= 60; if (Regex.IsMatch(bare, @"(32|x86)$")) s -= 5; return s;
  }
  // "Some.Game.v1.2.3-GOG" -> "Some Game"
  public static string Pretty(string folder) {
    string s = Regex.Replace(folder, @"\[[^\]]*\]|\([^)]*\)", " ");
    if (!s.Trim().Contains(" ")) s = Regex.Replace(s, @"(?<=\D)\.|\.(?=\D)|_", " ");
    s = Regex.Replace(s, @"\s+v\.?\s?\d[\w.]*.*$", "", Rx.Any);
    s = Regex.Replace(s, @"\s+", " ").Trim(' ', '-', '_');
    return s == "" ? folder : s;
  }
  // Big files written during the last minutes: the game is still being installed
  static bool Growing(string d) {
    try {
      var t = DateTime.Now.AddMinutes(-2);
      return new DirectoryInfo(d).EnumerateFiles("*", SearchOption.TopDirectoryOnly)
          .Any(f => f.Length > 1 << 20 && f.LastWriteTime > t && f.CreationTime > t);
    } catch { return false; }
  }
  // The place where the files really are: Windows names it for a running program when the folder is a link to another disk
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string name, int access,
      int share, IntPtr security, int how, int flags, IntPtr template);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int GetFinalPathNameByHandle(IntPtr h,
      StringBuilder s, int size, int flags);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  static readonly Dictionary<string, string> real = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
  public static string Real(string path) {
    if (path == "") return "";
    lock (real) { string known; if (real.TryGetValue(path, out known)) return known; }
    IntPtr h = CreateFile(path, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
    if (h == new IntPtr(-1)) return path;
    string r = path;
    try {
      var s = new StringBuilder(1024);
      int n = GetFinalPathNameByHandle(h, s, s.Capacity, 0);
      if (n > 0 && n < s.Capacity) r = s.ToString();
    } finally { CloseHandle(h); }
    if (r.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) r = @"\\" + r.Substring(8);
    else if (r.StartsWith(@"\\?\")) r = r.Substring(4);
    lock (real) real[path] = r;
    return r;
  }
  public static bool Under(string path, string dir) {
    return path != "" && dir != "" && (path.TrimEnd('\\') + "\\")
        .StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
  }
  public static List<Game> Scan(IEnumerable<string> roots, List<string> known) {
    var r = new List<Game>();
    foreach (string root in roots) {
      if (!Directory.Exists(root)) continue;
      string[] dirs;
      try { dirs = Directory.GetDirectories(root); } catch (Exception e) { Log.Error("folder " + root, e); continue; }
      foreach (string d in dirs) try {
        if ((new DirectoryInfo(d).Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
        if (known.Any(k => Under(k, d) || Under(d, k)) || Growing(d)) continue; string e = GuessExe(d); if (e == null) continue;
        r.Add(new Game {
          Id = "folder:" + d.ToLowerInvariant(), Store = "folder", Name = Pretty(Path.GetFileName(d)), Dir = d, Exe = e
        });
      } catch (Exception e) { Log.Error("folder " + d, e); }
    }
    return r.GroupBy(x => x.Id).Select(x => x.First()).ToList();
  }
  // Common names of game folders on every drive: offered in the first-run wizard
  public static List<string> Suggest() {
    var r = new List<string>();
    foreach (string d in Known.FixedDrives())
      foreach (string n in new[] { "Games", "Game", "My Games", "PC Games", "Игры" }) {
        string p = Path.Combine(d, n); if (Directory.Exists(p)) r.Add(p);
      }
    return r;
  }
  // Many different things lie in this folder, so it does not belong to one game
  public static bool Shared(string d) {
    string me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    var l = Settings.List("folders").Concat(new[] {
      Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Path.Combine(me, "Downloads"),
      Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
    }).Where(x => x != "");
    return Wrong(d) != null || l.Any(x => Under(x, d));
  }
  // A whole drive or a Windows folder would list every program as a game
  public static string Wrong(string p) {
    p = Known.Full(p); if (p == "" || !Directory.Exists(p)) return "folder.missing"; if (p.Length <= 3) return "folder.drive";
    foreach (var sf in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
        Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
        Environment.SpecialFolder.UserProfile }) {
      string s = Environment.GetFolderPath(sf);
      if (s != "" && string.Equals(s, p, StringComparison.OrdinalIgnoreCase)) return "folder.system";
    }
    return Under(p, Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ? "folder.system" : null;
  }
}
}
