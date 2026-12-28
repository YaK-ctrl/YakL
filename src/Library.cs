// The game list: what the stores found + what the user changed (favourites, hidden, own names, play time).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace YakL {

class Game {
  public string Id = "", Name = "", Store = "", Exe = "", Args = "", WorkDir = "", Uri = "", Dir = "", SteamId = "", Rom = "";
  public long StoreSeconds, StoreLast, Size;      // from the store itself: play time, last start as Unix time, bytes on disk
  bool app;
  public bool IsApp {                       // a program, not a game
    get { return Kind == "" ? app : Kind == "app"; }
    set { app = value; }
  }
  // changed by the user
  public string OwnName = "", OwnSteamId = "", OwnExe = "", OwnArgs = "";
  public string Sound = "", With = "";      // sound output of the game, a program that starts together with it
  public string Kind = "";                  // "app" or "game" when the user has moved it to the other tab
  public bool Fav, Hidden; public long Seconds, Last, Added;
  public long Often, OftenAt;               // how often a program is started: thousandths, and when that was counted
  public List<string> Tags = new List<string>();      // collections of the user

  public string Program { get { return OwnExe != "" ? OwnExe : Exe; } }
  public string Options { get { return OwnArgs == "" ? Args : (Args + " " + OwnArgs).Trim(); } }
  // the program belongs to a store (Battle.net, Riot Games) and opens the game that lives in another folder
  public bool Client { get { return Dir != "" && Exe != "" && !Folders.Under(Exe, Dir); } }
  // started by its own file, not by a store
  public bool Own { get { return Uri == "" && Exe != "" && Store != "demo" && Rom == ""; } }
  public string Title { get { return OwnName != "" ? OwnName : Name; } }
  public bool Main;                         // of several copies of one game this one is started
  public bool AsXbox, NoAsk, Quiet;         // the controller as an Xbox one, no administrator, no music on its page
  public List<Game> Copies;                 // the same game in several places: all of them, null: only one
  public string AppId { get { return OwnSteamId != "" ? (OwnSteamId == "0" ? "" : OwnSteamId) : SteamId; } }
  public long Played {
    get { var c = Copies; return c == null ? Math.Max(Seconds, StoreSeconds) : c.Sum(x => Math.Max(x.Seconds, x.StoreSeconds)); }
  }
  public long LastTime {
    get { var c = Copies; return c == null ? Math.Max(Last, StoreLast) : c.Max(x => Math.Max(x.Last, x.StoreLast)); }
  }
  public bool Startable { get { return Uri != "" || Exe != ""; } }


  public Dictionary<string, object> Pack() {
    return new Dictionary<string, object> {
      { "Id", Id }, { "Name", Name }, { "Store", Store }, { "Exe", Exe }, { "Args", Args }, { "WorkDir", WorkDir },
      { "Uri", Uri }, { "Dir", Dir }, { "SteamId", SteamId }, { "StoreSeconds", StoreSeconds }, { "StoreLast", StoreLast },
      { "Size", Size }, { "IsApp", app }, { "Rom", Rom }
    };
  }
  public static Game Unpack(object o) {
    return new Game {
      Id = J.Str(o, "Id"), Name = J.Str(o, "Name"), Store = J.Str(o, "Store"), Exe = J.Way(o, "Exe"), Args = J.Str(o, "Args"),
      WorkDir = J.Way(o, "WorkDir"), Uri = J.Str(o, "Uri"), Dir = J.Way(o, "Dir"), SteamId = J.Digits(o, "SteamId"),
      StoreSeconds = J.Num(o, "StoreSeconds"), StoreLast = J.Num(o, "StoreLast"), Size = J.Num(o, "Size"),
      IsApp = J.Bool(o, "IsApp"), Rom = J.Way(o, "Rom")
    };
  }
}

static class Library {
  static readonly object gate = new object(), scanGate = new object();
  static List<Game> found = new List<Game>();             // from stores and folders
  static List<Game> manual = new List<Game>();            // added by hand
  static Dictionary<string, object> marks = new Dictionary<string, object>();      // id -> what the user changed
  public static event Action Changed;
  static string FoundFile { get { return Paths.In("cache", "games.json"); } }
  static string MarksFile { get { return Paths.In("library.json"); } }

  // The last known list is shown at once, a fresh scan follows in the background
  public static void Load() {
    lock (gate) {
      found = J.List(J.Load(FoundFile)).Select(Game.Unpack).Where(g => g.Id != "" && g.Name != "").ToList();
      object d = J.Load(MarksFile);
      manual = J.List(d, "manual").Select(Game.Unpack).Where(g => g.Id != "" && g.Name != "").ToList();
      marks = J.Get(d, "marks") as Dictionary<string, object> ?? new Dictionary<string, object>();
      foreach (var g in found.Concat(manual)) Apply(g);
    }
  }
  static void Apply(Game g) {
    object m; if (!marks.TryGetValue(g.Id, out m)) return;
    g.OwnName = J.Str(m, "name");
    g.OwnSteamId = J.Digits(m, "steam");
    g.OwnExe = J.Way(m, "exe");
    g.OwnArgs = J.Str(m, "args");
    g.Sound = J.Str(m, "sound");
    g.With = J.Way(m, "with");
    g.Kind = J.Str(m, "kind");
    g.Tags = J.List(m, "tags").Select(Convert.ToString).Where(x => x != "").ToList();
    g.Fav = J.Bool(m, "fav");
    g.Hidden = J.Bool(m, "hidden");
    g.Seconds = J.Num(m, "sec");
    g.Last = J.Num(m, "last");
    g.Added = J.Num(m, "added");
    g.Often = J.Num(m, "often");
    g.OftenAt = J.Num(m, "oftenAt");
    g.Main = J.Bool(m, "main");
    g.AsXbox = J.Bool(m, "xbox");
    g.NoAsk = J.Bool(m, "noask");
    g.Quiet = J.Bool(m, "quiet");
  }
  static void SaveMarks() {
    try {
      J.Save(MarksFile, new Dictionary<string, object> { {
        "manual", manual.Select(g => (object)g.Pack()).ToArray()
      }, { "marks", marks } });
    } catch (Exception e) { Log.Error("library", e); }
  }
  // Remember what the user changed in this game
  public static void Keep(Game g, bool tell = true) {
    lock (gate) {
      marks[g.Id] = new Dictionary<string, object> {
        { "name", g.OwnName }, { "steam", g.OwnSteamId }, { "fav", g.Fav }, { "hidden", g.Hidden }, { "sec", g.Seconds },
        { "last", g.Last }, { "added", g.Added }, { "exe", g.OwnExe }, { "args", g.OwnArgs }, { "kind", g.Kind },
        { "tags", g.Tags.ToArray() }, { "sound", g.Sound }, { "with", g.With },
        { "often", g.Often }, { "oftenAt", g.OftenAt }, { "main", g.Main }, { "xbox", g.AsXbox }, { "noask", g.NoAsk },
        { "quiet", g.Quiet }
      };
      SaveMarks();
      // a scan may have replaced the object
      foreach (var x in found.Concat(manual)) if (x.Id == g.Id && !ReferenceEquals(x, g)) Apply(x);
    }
    if (tell) Tell();
  }
  static void Tell() { var c = Changed; if (c != null) c(); }
  // The game may have been changed on its page while it was running, so the fresh copy is used
  public static void AddTime(string id, long seconds) {
    Game g;
    lock (gate) g = found.Concat(manual).FirstOrDefault(x => x.Id == id);
    if (g == null) return;
    if (!g.IsApp) Played.Add(id, DateTime.Now.AddSeconds(-seconds), DateTime.Now);
    g.Seconds = Math.Max(g.Seconds, g.StoreSeconds) + seconds;
    g.Last = Unix(DateTime.UtcNow);
    Keep(g, false);
  }

  public static List<Game> All {
    get { if (Settings.Bool("demo")) return Demo.Games; lock (gate) return found.Concat(manual).ToList(); }
  }
  public static Game Find(string id) { return All.FirstOrDefault(g => g.Id == id); }
  // One tile for a game that is installed twice
  public static List<Game> Games(string sort = null) { return Sort(YakL.Twins.Fold(Each), sort ?? Settings.Str("sort")); }
  // Every copy by itself
  public static List<Game> Each { get { return All.Where(g => !g.Hidden && !g.IsApp).ToList(); } }
  // The programs in use come first, the others by name
  public static List<Game> Apps {
    get {
      long now = Unix(DateTime.UtcNow);
      return Sort(All.Where(g => !g.Hidden && g.IsApp), "name").OrderByDescending(g => Often(g, now)).ToList();
    }
  }
  // A start counts as one and loses a half of its weight in a month: last year's favourite does not stay in front forever
  public static double Often(Game g, long now) {
    return g.Often <= 0 ? 0 : g.Often * Math.Pow(.5, Math.Max(0, now - g.OftenAt) / (30 * 86400.0));
  }
  public static void Count(Game g, long now) {
    g.Often = (long)Math.Round(Often(g, now)) + 1000;
    g.OftenAt = now;
  }
  public static List<string> Tags {
    get {
      return Games().SelectMany(g => g.Tags).Distinct(StringComparer.CurrentCultureIgnoreCase)
        .OrderBy(Text.Order, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
  }
  public static bool Tagged(Game g, string tag) { return g.Tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase); }
  public static void Tag(Game g, string tag, bool on) {
    tag = (tag ?? "").Trim();
    if (tag == "" || Tagged(g, tag) == on) return;
    if (on) g.Tags = g.Tags.Concat(new[] { tag }).ToList();
    else g.Tags = g.Tags.Where(x => !string.Equals(x, tag, StringComparison.CurrentCultureIgnoreCase)).ToList();
    Keep(g);
  }
  public static List<Game> Hidden { get { return Sort(All.Where(g => g.Hidden), "name"); } }
  public static List<Game> Sort(IEnumerable<Game> l, string how) {
    var byName = StringComparer.CurrentCultureIgnoreCase;
    Func<Game, string> name = g => Text.Order(g.Title);
    if (how == "name") return l.OrderBy(name, byName).ToList();
    if (how == "time") return l.OrderByDescending(g => g.Played).ThenBy(name, byName).ToList();
    if (how == "store") return l.OrderBy(g => Stores.NameOf(g.Store), byName).ThenBy(name, byName).ToList();
    // recent: a freshly installed game counts as recent too
    return l.OrderByDescending(g => Math.Max(g.LastTime, g.Added)).ThenBy(name, byName).ToList();
  }

  // A game left the list and was not uninstalled: its disk is unplugged, its store is turned off, its folder is not searched
  // any more. When it comes back it is not a new one
  public static Func<string, bool> There = Directory.Exists;
  static bool Away(Game g) {
    if (!Stores.On(g.Store)) return true;
    string at = g.Rom != "" ? g.Rom : g.Dir;
    if (at == "") return false;
    try { return !There(Path.GetPathRoot(at)) || Directory.Exists(at) || File.Exists(at); } catch (ArgumentException) { return false; }
  }
  // Slow: call from a background thread. Returns how many new games appeared
  public static int Scan() {
    lock (scanGate) {
      List<Game> old; lock (gate) old = found.ToList(); var fresh = new List<Game>();
      foreach (var s in Stores.All) {
        if (!Stores.On(s.Id)) continue;
        try { fresh.AddRange(s.Scan()); }
        // a broken store keeps its previous games
        catch (Exception e) { Log.Error("store " + s.Id, e); fresh.AddRange(old.Where(g => g.Store == s.Id)); }
      }
      fresh = Twins(fresh); List<Game> hand; lock (gate) hand = manual.ToList();
      // A game from a chosen folder may already be known to a store, or added by hand
      var known = fresh.Select(g => g.Dir).Concat(hand.Select(g => g.Dir)).Where(d => d != "").ToList();
      if (Stores.On("folder"))
        try { fresh.AddRange(Folders.Scan(Settings.List("folders"), known)); } catch (Exception e) { Log.Error("folders", e); }
      long now = Unix(DateTime.UtcNow); int added = 0; bool first = old.Count == 0, same;
      var here = new HashSet<string>(fresh.Select(g => g.Id));
      var away = old.Where(g => !here.Contains(g.Id) && Away(g)).ToList();
      lock (gate) {
        away = away.Where(g => !marks.ContainsKey(g.Id)).ToList();
        foreach (var g in away) marks[g.Id] = new Dictionary<string, object> { { "added", g.Added } };
        foreach (var g in fresh)
          if (!marks.ContainsKey(g.Id) && old.All(x => x.Id != g.Id)) {
            added++; if (!first) marks[g.Id] = new Dictionary<string, object> { { "added", now } };
          }
        foreach (var g in fresh) {
          Apply(g);
          if (g.SteamId == "") {
            var was = old.FirstOrDefault(x => x.Id == g.Id && x.Name == g.Name); if (was != null) g.SteamId = was.SteamId;
          }
        }
        Func<List<Game>, string> look = l => J.Text(l.Select(g => (object)g.Pack()).ToArray());
        same = look(old) == look(fresh);
        found = fresh;
        if (added > 0 && !first || away.Count > 0) SaveMarks();
      }
      if (same) return 0;      // nothing is new: nothing is drawn again
      KeepFound();
      Log.Write("scan: " + fresh.Count + " games (" + string.Join(", ", fresh.GroupBy(g => g.Store)
          .Select(g => g.Key + " " + g.Count())) + "), new: " + added);
      Tell();
      return added;
    }
  }
  // Also remembers Steam numbers that were found by name
  public static void KeepFound() {
    lock (gate)
      try { J.Save(FoundFile, found.Select(g => (object)g.Pack()).ToArray()); } catch (Exception e) { Log.Error("cache", e); }
  }
  // One folder claimed by two stores (a Steam game that also registers with Ubisoft, EA or Rockstar) is one game.
  // The first store in Stores.All order wins: Steam, Epic, GOG come before publishers' own launchers
  public static List<Game> Twins(List<Game> l) {
    var r = new List<Game>();
    foreach (var g in l)
      if (g.Dir == "" || !r.Any(x => x.Dir != "" && x.Store != g.Store && (Folders.Under(g.Dir, x.Dir) || Folders.Under(x.Dir,
          g.Dir))))
        r.Add(g);
    return r;
  }

  // What the makers of an engine wrote into the file instead of the name of the game
  static readonly Regex Engine = new Regex(@"^(bootstrap ?packaged ?game|unreal ?engine.*|unity( ?player)?|nw(\.?js)?|node-?webkit|electron|chromium|godot.*|(created with )?game ?maker.*|rpg ?maker.*|rpg_?rt|rgss.*|adobe.*|macromedia.*|(java|openjdk).*|l(o|ö)ve|python.*|ren'?py|product ?name|todo.*|<.*|(my ?)?(new ?)?(game|project|product|unity ?project|application|app|program)|launcher|setup|windowsapplication\d*|consoleapplication\d*)$", Rx.Any),
      Plain = new Regex(@"^(game|nw|launcher|launch|start|play|run|main|app|player|rpg_rt|client|application|x64|win64)$", Rx.Any);
  public static string NameOf(string file, string product) {
    product = (product ?? "").Trim();
    if (product != "" && product.Length < 60 && !Engine.IsMatch(product)) return product;
    string bare = Path.GetFileNameWithoutExtension(file), dir = Path.GetDirectoryName(file) ?? "";
    bare = Regex.Replace(bare, @"-(Win64|Win32|WinGDK)-Shipping$", "", Rx.Any);
    if (!Plain.IsMatch(bare) || dir == "" || Folders.Shared(dir)) return bare;
    string s = Folders.Pretty(Path.GetFileName(dir.TrimEnd('\\')));
    return s == "" ? bare : s;
  }
  public static Game AddFile(string file, bool app) {
    string ext = Path.GetExtension(file).ToLowerInvariant(), name = Path.GetFileNameWithoutExtension(file), exe = file, args = "",
        uri = "", work = "";
    if (ext == ".lnk") { Shortcut.Read(file, out exe, out args, out work); if (exe == "") { exe = ""; uri = file; } }
    else if (ext == ".url") {
      uri = File.ReadAllLines(file).Where(x => x.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
          .Select(x => x.Substring(4)).FirstOrDefault() ?? "";
      exe = "";
      if (!Runner.GoodUri(uri)) return null;
    }
    else if (ext != ".exe" && ext != ".bat" && ext != ".cmd") return null;
    if (uri == "" && ext != ".lnk") {
      string product = "";
      try { if (ext == ".exe") product = System.Diagnostics.FileVersionInfo.GetVersionInfo(file).ProductName; } catch { }
      name = NameOf(file, product);
    }
    var g = new Game {
      Id = "manual:" + Guid.NewGuid().ToString("N").Substring(0, 12), Store = "manual", Name = name, Exe = exe, Args = args,
      WorkDir = work, Uri = uri, Dir = exe == "" || app || Folders.Shared(Path.GetDirectoryName(exe)) ? ""
      : Path.GetDirectoryName(exe), IsApp = app,
      Added = Unix(DateTime.UtcNow)
    };
    lock (gate) { if (manual.Any(x => x.Exe == g.Exe && x.Uri == g.Uri && x.Args == g.Args)) return null; manual.Add(g); }
    Keep(g); return g;
  }
  // Only the card disappears: files of the game are never touched
  public static void RemoveManual(Game g) { lock (gate) { manual.RemoveAll(x => x.Id == g.Id); SaveMarks(); } Tell(); }
  public static void PutBack(Game g) { lock (gate) { if (manual.All(x => x.Id != g.Id)) manual.Add(g); } Keep(g); }
  public static long Unix(DateTime utc) { return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
  public static DateTime FromUnix(long s) {
    return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(s).ToLocalTime();
  }
}
}
