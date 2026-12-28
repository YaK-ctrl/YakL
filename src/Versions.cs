// Is there a newer version of the game than the one on the disk, and are its mods older than the game itself.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace YakL {

static class Versions {
  // "Patch 1.6.2 is here" -> 1, 6, 2
  public static int[] Numbers(string s) {
    var m = Regex.Match(s ?? "", @"(?<![\w.,])v?(\d{1,6}(?:\.\d{1,6}){1,4})", Rx.Any);
    return m.Success ? m.Groups[1].Value.Split('.').Select(int.Parse).ToArray() : null;
  }
  // Only the part that both have: 1.6 and 1.6.4850 are the same version
  public static int Compare(int[] a, int[] b) {
    for (int k = 0; k < a.Length && k < b.Length; k++) if (a[k] != b[k]) return a[k].CompareTo(b[k]);
    return 0;
  }
  static readonly Regex Trial = new Regex(@"\b(beta|test|testing|experimental|PTB|preview)\b", Rx.Any);

  // The version written in the game itself, "" when it does not tell
  static readonly Dictionary<string, string> kept = new Dictionary<string, string>();
  public static string Of(Game g) {
    string exe = g.Program;
    if (exe == "" || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)) return "";
    string key = exe + "|" + File.GetLastWriteTimeUtc(exe).Ticks, r;
    lock (kept) if (kept.TryGetValue(key, out r)) return r;
    try { r = Read(exe, g.Dir); } catch (Exception e) { Log.Error("version of " + g.Title, e); r = ""; }
    lock (kept) kept[key] = r;
    return r;
  }
  public static string Read(string exe, string root) {
    string dir = Path.GetDirectoryName(exe), name = Path.GetFileNameWithoutExtension(exe);
    foreach (string d in new[] { root, dir }.Where(x => x != "").Distinct())
      foreach (string f in new[] { "version.txt", "build.txt" }) {
        string p = Path.Combine(d, f);
        if (!File.Exists(p) || new FileInfo(p).Length > 5000) continue;
        var m = Regex.Match(Regex.Replace(File.ReadAllText(p), @"[.\-_ ]?\d{4}-\d\d-\d\d\S*", ""), @"v?\d+(\.\d+)+", Rx.Any);
        if (m.Success) return m.Value;
      }
    string data = Path.Combine(dir, name + "_Data");
    bool unity = Directory.Exists(data);
    if (unity) {
      // Unity writes the version of the game into the first part of this file
      string f = Path.Combine(data, "globalgamemanagers");
      if (File.Exists(f))
        using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
          var b = new byte[(int)Math.Min(s.Length, 65536)];
          int n = s.Read(b, 0, b.Length);
          string t = Encoding.GetEncoding(28591).GetString(b, 0, n);
          string best = Regex.Matches(t, @"(?<![\w.])\d{1,4}(\.\d{1,6}){1,4}[A-Za-z0-9.\-]{0,14}").Cast<Match>()
              .Select(x => x.Value.TrimEnd('.', '-')).Where(x => !Regex.IsMatch(x, @"^\d+\.\d+\.\d+[abfp]\d") && x != "1.0")
              .OrderByDescending(x => x.Count(c => c == '.')).ThenByDescending(x => x.Length).FirstOrDefault();
          if (best != null) return Regex.Match(best, @"^\d+(\.\d+)+").Value;
        }
      return "";      // the file itself carries the version of Unity
    }
    var i = FileVersionInfo.GetVersionInfo(exe);
    string v = (i.ProductVersion ?? "").Trim();
    if (v.StartsWith("++UE")) { var m = Regex.Match(v, @"(?<=[.\-])v\d+(\.\d+)+", Rx.Any); return m.Success ? m.Value : ""; }
    if ((i.CompanyName ?? "").StartsWith("Epic Games") || Regex.IsMatch(v, @"^[01](\.0)+$")) return "";
    var q = Regex.Match(v, @"^v?\d+(\.\d+)+", Rx.Any);
    return q.Success ? q.Value : "";
  }

  // Steam's own record of an installed game
  public static string Manifest(string id) {
    if (id == "" || SteamStore.Root == "") return "";
    return SteamStore.Libraries(SteamStore.Root).Select(x => Path.Combine(x, "steamapps", "appmanifest_" + id + ".acf"))
        .FirstOrDefault(File.Exists) ?? "";
  }
  public static string Text_(string f) {
    using (var s = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
        Encoding.UTF8)) return s.ReadToEnd();
  }
  // The name of a text and what goes into it. Null: nothing can be said for sure
  public class Said { public string Key = "", A = "", B = ""; public bool Up; }
  public static Said Steam(string acf) {
    object d = J.Get(Vdf.Parse(acf), "AppState");
    long have = J.Num(d, "buildid"), want = J.Num(d, "TargetBuildID");
    if (have == 0) return null;
    bool up = (J.Num(d, "StateFlags") & 2) != 0 || want != 0 && want != have;
    return new Said { Key = up ? "ver.steam" : "ver.last", Up = up };
  }
  // A game without a store: its number or the date of its file against the news about updates
  public static Said News(string mine, DateTime made, List<NewsItem> news) {
    var ups = news.Where(n => n.Kind >= 12 && n.Kind <= 14 && !Trial.IsMatch(n.Name)).ToList();
    if (ups.Count == 0) return null;
    var have = Numbers(mine);
    if (have != null && have[0] < 1000) {
      var l = ups.Select(n => Numbers(n.Name)).Where(v => v != null && Math.Abs(v[0] - have[0]) <= 3).ToList();
      if (l.Count > 0) {
        int[] top = l[0];
        foreach (var v in l) { int c = Compare(v, top); if (c > 0 || c == 0 && v.Length > top.Length) top = v; }
        return Compare(top, have) > 0 ? new Said { Key = "ver.number", A = string.Join(".", top), B = mine.TrimStart('v', 'V'), Up = true }
            : new Said { Key = "ver.last" };
      }
    }
    if (made == DateTime.MinValue) return null;
    // A day more: the maker builds the game a little earlier than he writes about it
    var late = ups.Where(n => n.Date.Date > made.Date.AddDays(1)).OrderByDescending(n => n.Date).FirstOrDefault();
    return late == null ? new Said { Key = "ver.last" }
        : new Said { Key = "ver.date", A = L.Date(late.Date, true), B = L.Date(made, true), Up = true };
  }
  // Slow: reads files. Epic, Xbox and others keep their games fresh themselves
  public static Said About(Game g, List<NewsItem> news) {
    if (!Settings.Bool("versions") || g.IsApp || g.Rom != "") return null;
    try {
      if (g.Store == "steam") { string f = Manifest(g.SteamId); return f == "" ? null : Steam(Text_(f)); }
      if (g.Store != "folder" && g.Store != "manual" && g.Store != "gog" || !File.Exists(g.Program)) return null;
      return News(Of(g), File.GetLastWriteTime(g.Program), news);
    } catch (Exception e) { Log.Error("newer version of " + g.Title, e); return null; }
  }
}

// The game was updated and its mods were not: it may crash. Said until the game is started or the player agrees
static class Mods {
  public class Mark { public string Build = ""; public long At, Old, All; }
  static readonly object gate = new object();
  static string FilePath { get { return Paths.In("mods.json"); } }
  static Dictionary<string, Mark> marks;
  static string from = "";
  static Dictionary<string, Mark> Marks {
    get {
      if (marks != null && from == FilePath) return marks;
      from = FilePath;
      marks = new Dictionary<string, Mark>();
      var d = J.Load(FilePath) as Dictionary<string, object>;
      if (d != null) foreach (var x in d)
        marks[x.Key] = new Mark { Build = J.Str(x.Value, "build"), At = J.Num(x.Value, "at"), Old = J.Num(x.Value, "old"), All = J.Num(x.Value, "all") };
      return marks;
    }
  }
  static void Save() {
    J.Save(FilePath, Marks.ToDictionary(x => x.Key, x => (object)new Dictionary<string, object> {
      { "build", x.Value.Build }, { "at", x.Value.At }, { "old", x.Value.Old }, { "all", x.Value.All }
    }));
  }
  // Skins and maps in the workshop of online games are not mods
  static readonly string[] Not = { "252490", "241100", "228980", "730", "440", "570" };
  public static List<long> Workshop(string acf) {
    var d = J.Get(Vdf.Parse(acf), "AppWorkshop", "WorkshopItemsInstalled") as Dictionary<string, object>;
    return d == null ? new List<long>() : d.Values.Select(x => J.Num(x, "timeupdated")).Where(x => x > 0).ToList();
  }
  public static string Folder(Game g) {
    try {
      if (g.Dir != "")
        foreach (string s in new[] { "Mods", "lml", @"BepInEx\plugins" }) {
          string p = Path.Combine(g.Dir, s);
          if (Directory.Exists(p) && Directory.EnumerateFileSystemEntries(p).Any()) return p;
        }
      string own = string.Join("_", g.Name.Split(Path.GetInvalidFileNameChars()));
      string x = Path.Combine(Shots.Docs, "Paradox Interactive", own, "mod");
      return Directory.Exists(x) ? x : "";
    } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return ""; }
  }
  static List<long> Dates(Game g) {
    var r = new List<long>();
    if (Not.Contains(g.AppId)) return r;
    if (g.Store == "steam") {
      string m = Versions.Manifest(g.SteamId);
      string f = m == "" ? "" : Path.Combine(Path.GetDirectoryName(m), "workshop", "appworkshop_" + g.SteamId + ".acf");
      if (File.Exists(f)) r.AddRange(Workshop(Versions.Text_(f)));
    }
    string d = Folder(g);
    if (d == "") return r;
    if (Path.GetFileName(d) == "mod")      // Paradox: the workshop writes its own files here too
      r.AddRange(Directory.GetFiles(d, "*.mod").Where(x => !Path.GetFileName(x).StartsWith("ugc_"))
          .Select(x => Library.Unix(File.GetLastWriteTimeUtc(x))));
    else {
      r.AddRange(Directory.GetDirectories(d).Where(x => !Path.GetFileName(x).StartsWith("."))
          .Select(x => Library.Unix(Directory.GetLastWriteTimeUtc(x))));
      if (d.EndsWith("plugins")) r.AddRange(Directory.GetFiles(d, "*.dll").Select(x => Library.Unix(File.GetLastWriteTimeUtc(x))));
    }
    return r;
  }
  // The build of the game and when it came to this PC
  static string Build(Game g, out long at) {
    at = Library.Unix(DateTime.UtcNow);
    if (g.Store != "steam") return Versions.Of(g);
    string f = Versions.Manifest(g.SteamId);
    if (f == "") return "";
    object d = J.Get(Vdf.Parse(Versions.Text_(f)), "AppState");
    if (J.Num(d, "LastUpdated") > 0) at = J.Num(d, "LastUpdated");
    return J.Str(d, "buildid");
  }
  public static Mark Next(Mark old, string build, long at, long last, List<long> mods) {
    var r = new Mark { Build = build, All = mods.Count, At = old == null ? 0 : old.At };
    if (old != null && old.Build != build) r.At = at;
    if (last > r.At) r.At = 0;      // started after the update: the player has seen it already
    r.Old = r.At > 0 ? mods.Count(m => m < r.At) : 0;
    if (r.Old == 0) r.At = 0;
    return r;
  }
  // Slow: in the background after every search for games
  public static void Refresh(List<Game> games) {
    if (!Settings.Bool("mods")) return;
    lock (gate) {
      bool any = false;
      foreach (var g in games)
        try {
          if (g.IsApp || g.Rom != "" || g.Store == "demo") continue;
          var dates = Dates(g);
          Mark had;
          Marks.TryGetValue(g.Id, out had);
          long at;
          string build = dates.Count == 0 ? "" : Build(g, out at);
          if (build == "") { if (had != null) any |= Marks.Remove(g.Id); continue; }
          Build(g, out at);
          var now = Next(had, build, at, g.LastTime, dates);
          if (had != null && had.Build == now.Build && had.At == now.At && had.Old == now.Old && had.All == now.All) continue;
          Marks[g.Id] = now;
          any = true;
          if (now.Old > 0) Log.Write("mods are older than the game: " + g.Title);
        } catch (Exception e) { Log.Error("mods of " + g.Title, e); }
      if (any) try { Save(); } catch (Exception e) { Log.Error("mods", e); }
    }
  }
  public static Mark Warn(Game g) {
    if (!Settings.Bool("mods") || !System.Threading.Monitor.TryEnter(gate, 20)) return null;
    try { Mark m; return Marks.TryGetValue(g.Id, out m) && m.At > 0 && m.Old > 0 && g.LastTime <= m.At ? m : null; }
    finally { System.Threading.Monitor.Exit(gate); }
  }
  public static void Fine(Game g) {
    lock (gate) {
      Mark m;
      if (!Marks.TryGetValue(g.Id, out m)) return;
      m.At = m.Old = 0;
      try { Save(); } catch (Exception e) { Log.Error("mods", e); }
    }
  }
  public static void Menu(Win w, Game g) {
    var m = Warn(g);
    if (m == null) return;
    string d = Folder(g);
    var l = new List<Entry> { new Entry { Icon = "\uE73E", Text = L.T("mods.fine"), Do = () => { Fine(g); w.TopScreen.Fresh(); } } };
    if (d != "") l.Add(new Entry { Icon = "\uE8B7", Text = L.T("mods.folder"), Do = () => Runner.Explore(d) });
    var p = Popup.Menu(L.T("mods.title"), l);
    p.Text = L.T("mods.text", L.Date(Library.FromUnix(m.At), false), m.Old, m.All);
    w.Show(p);
  }
}
}
