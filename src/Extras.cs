// Achievements, disk space, Steam downloads and free games. Everything here only reads: nothing is changed in stores or games.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace YakL {

// ---------- achievements: Steam keeps them in small binary files on this PC ----------
class Bin {
  public string Key = "", Value; public long Num; public List<Bin> Kids;
  public Bin this[string k] {
    get { return Kids == null ? null : Kids.FirstOrDefault(x => x.Key.Equals(k, StringComparison.OrdinalIgnoreCase)); }
  }
  public string Str { get { return Value ?? (Kids == null ? Num.ToString(CultureInfo.InvariantCulture) : ""); } }

  // words: in newer files a key is only a number in this table
  public static Bin Read(byte[] b, string[] words = null) {
    int i = 0; var r = new Bin { Kids = new List<Bin>() }; Fill(b, ref i, r, 0, words); return r;
  }
  static string Word(byte[] b, ref int i) {
    int e = Array.IndexOf(b, (byte)0, i); if (e < 0) throw new InvalidDataException("cut off");
    string s = Encoding.UTF8.GetString(b, i, e - i); i = e + 1; return s;
  }
  static void Fill(byte[] b, ref int i, Bin to, int deep, string[] words) {
    if (deep > 32) throw new InvalidDataException("too deep");
    while (i < b.Length) {
      byte t = b[i++]; if (t == 8) return;
      var x = new Bin(); to.Kids.Add(x);
      if (words == null) x.Key = Word(b, ref i); else { x.Key = words[BitConverter.ToInt32(b, i)]; i += 4; }
      if (t == 0) { x.Kids = new List<Bin>(); Fill(b, ref i, x, deep + 1, words); }
      else if (t == 1) x.Value = Word(b, ref i);
      else if (t == 2) { x.Num = BitConverter.ToUInt32(b, i); i += 4; }
      else if (t == 3) { x.Value = BitConverter.ToSingle(b, i).ToString(CultureInfo.InvariantCulture); i += 4; }
      else if (t == 7) { x.Num = BitConverter.ToInt64(b, i); i += 8; }
      else throw new InvalidDataException("unknown type " + t);
    }
  }
}

class Feat {
  public string Api = "", Name = "", About = "", Icon = "", Gray = "";
  public bool Secret, Done;
  public DateTime When;
  public double Rare = -1;
}

static class Feats {
  static string Say(Bin v) {
    if (v == null) return ""; if (v.Kids == null) return v.Str.Trim();
    foreach (string l in new[] { L.Steam, "english" }) { var x = v[l]; if (x != null && x.Str.Trim() != "") return x.Str.Trim(); }
    return "";
  }
  // schema: what achievements exist. mine: which of them this player has, one bit for each
  public static List<Feat> Merge(Bin schema, Bin mine) {
    var r = new List<Feat>();
    var stats = schema.Kids.Count == 0 ? null : schema.Kids[0]["stats"];
    var my = mine == null || mine.Kids.Count == 0 ? null : mine.Kids[0];
    if (stats == null || stats.Kids == null) return r;
    foreach (var s in stats.Kids) {
      var bits = s["bits"]; if (bits == null || bits.Kids == null) continue;
      var u = my == null ? null : my[s.Key];
      var times = u == null ? null : u["AchievementTimes"];
      var data = u == null ? null : u["data"];
      long mask = data == null ? 0 : data.Num;
      foreach (var q in bits.Kids) {
        int n; var d = q["display"]; if (d == null || !int.TryParse(q.Key, out n) || n < 0 || n > 31) continue;
        var f = new Feat {
          Api = q["name"] == null ? "" : q["name"].Str, Name = Say(d["name"]), About = Say(d["desc"]), Icon = d["icon"] == null
          ? "" : d["icon"].Str, Gray = d["icon_gray"] == null ? "" : d["icon_gray"].Str, Secret = d["hidden"] != null
          && d["hidden"].Str == "1"
        };
        if (f.Name == "") f.Name = f.Api;
        var t = times == null ? null : times[q.Key];
        f.Done = (mask >> n & 1) != 0 || t != null && t.Num > 0;
        if (t != null && t.Num > 0) f.When = Library.FromUnix(t.Num);
        r.Add(f);
      }
    }
    return r;
  }
  // Newest first, then the locked ones from common to rare
  public static List<Feat> Sort(List<Feat> l) {
    return l.OrderBy(x => x.Done ? 0 : 1).ThenByDescending(x => x.Done ? x.When : DateTime.MinValue)
        .ThenByDescending(x => x.Rare).ToList();
  }
  // null: the game has no achievements, or Steam has not loaded them yet
  public static List<Feat> Of(Game g) {
    string root = SteamStore.Root, id = g.SteamId;
    if (g.Store != "steam" || root == "" || !Regex.IsMatch(id, @"^\d{1,10}$")) return null;
    string dir = Path.Combine(root, @"appcache\stats"), schema = Path.Combine(dir, "UserGameStatsSchema_" + id + ".bin");
    if (!File.Exists(schema)) return null;
    try {
      string mine = Mine(dir, id, Wishes.Account(root));
      var l = Merge(Bin.Read(File.ReadAllBytes(schema)), mine == null ? null : Bin.Read(File.ReadAllBytes(mine)));
      return l.Count == 0 ? null : Sort(l);
    } catch (Exception e) { Log.Error("achievements " + id, e); return null; }
  }
  // Several people use Steam on this PC: the one who is signed in now comes first, then the newest file. user: 7656119...
  public static string Mine(string dir, string id, string user) {
    long n;
    string me = long.TryParse(user, out n) ? "UserGameStats_" + (n - 76561197960265728) + "_" + id + ".bin" : "";
    return Directory.GetFiles(dir, "UserGameStats_*_" + id + ".bin")
        .OrderByDescending(f => string.Equals(Path.GetFileName(f), me, StringComparison.OrdinalIgnoreCase))
        .ThenByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
  }
  // How many players have it, in percent
  public static void AddRarity(List<Feat> l, string id) {
    string s = Net.Cached("https://api.steampowered.com/ISteamUserStats/GetGlobalAchievementPercentagesForApp/v2/?gameid=" + id,
        "rare_" + id + ".json", 7);
    if (s == null) return;
    try {
      var d = J.List(J.Parse(s), "achievementpercentages", "achievements").GroupBy(x => J.Str(x, "name"))
          .ToDictionary(x => x.Key, x => J.Str(x.First(), "percent"));
      foreach (var f in l) {
        string v;
        double p;
        if (d.TryGetValue(f.Api, out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out p))
          f.Rare = p;
      }
    } catch (Exception e) { Log.Error("rarity", e); }
  }
  static string Picture(string id, string name) {
    return Regex.IsMatch(name, @"^[\w]+\.jpg$") ? "https://cdn.akamai.steamstatic.com/steamcommunity/public/images/apps/" + id
        + "/" + name : "";
  }
  public static ListPage Page(Win w, Game g) {
    return new ListPage(w, L.T("feats.title"), L.T("feats.none"), 0, () => {
      var l = Of(g);
      if (l == null) return new Sheet();
      AddRarity(l, g.SteamId);
      l = Sort(l);
      int done = l.Count(x => x.Done);
      var r = new Sheet { Under = g.Title + "   ·   " + L.T("feats.count", done, l.Count), Part = (double)done / l.Count };
      foreach (var f in l) {
        bool hide = f.Secret && !f.Done;
        r.Lines.Add(new Line {
          Pic = Picture(g.SteamId, f.Done ? f.Icon : f.Gray), Icon = "\uE734", Title = hide ? L.T("feats.secret") : f.Name,
          Note = hide ? L.T("feats.secret.text") : f.About, Side = f.Done && f.When > DateTime.MinValue
          ? L.Date(f.When, true) : f.Rare >= 0 ? L.T("feats.rare", f.Rare.ToString(f.Rare < 10 ? "0.#" : "0",
          L.Culture)) : "", Dim = !f.Done
        });
      }
      return r;
    });
  }
}

// ---------- disk space ----------
static class Disk {
  static readonly object gate = new object(); static Dictionary<string, object> known;
  static string FilePath { get { return Paths.In("cache", "sizes.json"); } }
  // Links to other folders are not followed. stop: the page was closed
  public static long Count(string dir, Func<bool> stop) {
    long sum = 0; var todo = new Stack<string>(); todo.Push(dir);
    while (todo.Count > 0 && !stop())
      try {
        foreach (var x in new DirectoryInfo(todo.Pop()).EnumerateFileSystemInfos()) {
          if ((x.Attributes & FileAttributes.ReparsePoint) != 0) continue;
          var f = x as FileInfo;
          if (f != null) sum += f.Length;
          else todo.Push(x.FullName);
        }
      } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
    return sum;
  }
  // Stores that know the size are asked first, other folders are counted once in three days. -1: unknown
  public static long Of(Game g, Func<bool> stop) {
    if (g.Size > 0) return g.Size;
    if (g.Dir == "" || !Directory.Exists(g.Dir)) return -1;
    string key = g.Dir.ToLowerInvariant();
    long now = Library.Unix(DateTime.UtcNow);
    lock (gate) {
      if (known == null) known = J.Load(FilePath) as Dictionary<string, object> ?? new Dictionary<string, object>();
      object o;
      if (known.TryGetValue(key, out o) && now - J.Num(o, "at") < 3 * 86400) return J.Num(o, "size");
    }
    long n = Count(g.Dir, stop);
    if (stop()) return -1;
    lock (gate) {
      known[key] = new Dictionary<string, object> { { "size", n }, { "at", now } };
      try { J.Save(FilePath, known); } catch (Exception e) { Log.Error("sizes", e); }
    }
    return n;
  }
  public static string Say(long bytes) {
    double g = bytes / 1073741824.0;
    return g >= 1 ? L.T("size.gb", g.ToString(g < 10 ? "0.#" : "0", L.Culture)) : L.T("size.mb", Math.Max(1, bytes >> 20));
  }
  public static string Drives() {
    var r = new List<string>();
    foreach (var d in DriveInfo.GetDrives())
      try {
        if (d.DriveType == DriveType.Fixed && d.IsReady)
          r.Add(L.T("disk.free", d.Name.TrimEnd('\\'), Say(d.AvailableFreeSpace), Say(d.TotalSize)));
      } catch (Exception e) { Log.Error("drive " + d.Name, e); }
    return string.Join("   ·   ", r);
  }
  public static ListPage Page(Win w) {
    ListPage p = null; p = new ListPage(w, L.T("disk.title"), L.T("disk.none"), 0, () => {
      Func<bool> stop = () => p.Closed;
      var all = Library.Sort(Library.Each, "name").Where(g => g.Store != "demo").Select(g => new { G = g, N = Of(g, stop) })
          .Where(x => x.N > 0).OrderByDescending(x => x.N).ToList();
      long top = all.Count == 0 ? 1 : all[0].N, now = Library.Unix(DateTime.UtcNow);
      var old = all.Where(x => Stale(x.G, now)).ToList();
      var clean = old.Count == 0 ? new Line[0] : new[] { new Line {
        Icon = "\uE74D", Title = L.T("clean.title"), Note = L.T("clean.can", old.Count), Side = Say(old.Sum(x => x.N)), Do = () => w.Push(Clean(w))
      } };
      return new Sheet {
        Under = Drives(), Lines = clean.Concat(all.Select(x => new Line { Game = x.G, Title = x.G.Title, Note = Stores.NameOf(x.G.Store)
        + "   ·   " + L.Ago(x.G.LastTime), Side = Say(x.N), Part = (double)x.N / top, Do = () => w.OpenGame(x.G) })).ToList()
      };
    }); return p;
  }
  // Not played for two months, and not installed lately either. Only Steam knows that a game was never started:
  // others may have been played without the launcher
  const long Long = 60 * 86400;
  public static bool Stale(Game g, long now) {
    if (g.IsApp || g.Store == "demo" || Runner.Now != null && Runner.Now.Id == g.Id) return false;
    if (g.LastTime == 0 && g.Store != "steam") return false;
    long last = Math.Max(g.LastTime, g.Added);
    try { if (g.Dir != "" && Directory.Exists(g.Dir)) last = Math.Max(last, Library.Unix(Directory.GetCreationTimeUtc(g.Dir))); }
    catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
    return now - last > Long;
  }
  public static ListPage Clean(Win w) {
    ListPage p = null;
    p = new ListPage(w, L.T("clean.title"), L.T("clean.none"), 0, () => {
      long now = Library.Unix(DateTime.UtcNow);
      var l = Library.Sort(Library.Each, "name").Where(g => Stale(g, now)).Select(g => new { G = g, N = Of(g, () => p.Closed) })
          .Where(x => x.N > 0).OrderByDescending(x => x.N).ToList();
      return new Sheet {
        Under = l.Count == 0 ? Drives() : L.T("clean.under", Say(l.Sum(x => x.N))), Lines = l.Select(x => new Line {
          Game = x.G, Title = x.G.Title, Note = Stores.NameOf(x.G.Store) + "   ·   " + L.Ago(x.G.LastTime), Side = Say(x.N),
          Do = () => Erase(w, x.G, x.N)
        }).ToList()
      };
    });
    return p;
  }
  // The launcher deletes nothing itself: Steam or Windows does it, and each asks once more
  static void Erase(Win w, Game g, long size) {
    bool steam = g.Store == "steam";
    var i = new List<Entry> { new Entry { Icon = "\uE946", Text = L.T("game.page"), Do = () => w.OpenGame(g) } };
    if (Settings.Bool("saves")) i.Add(new Entry { Icon = "\uE74E", Text = L.T("saves.title"), Do = () => w.Push(Saves.Page(w, g)) });
    if (!steam && Directory.Exists(g.Dir)) i.Add(new Entry { Icon = "\uE8B7", Text = L.T("game.folder"), Do = () => Runner.OpenFolder(g) });
    i.Add(new Entry {
      Icon = "\uE74D", Text = L.T(steam ? "game.uninstall" : "clean.windows"),
      Do = () => { if (steam) Runner.Store("steam://uninstall/" + g.SteamId); else Runner.Programs(); }
    });
    var q = Popup.Menu(g.Title, i);
    q.Text = L.T("clean.ask", Say(size));
    w.Show(q);
  }
}

// ---------- downloads of Steam and Epic ----------
class Load {
  public string Id = "", Name = "";
  public long All, Got;
  public bool Paused, Epic;
  public int Percent { get { return All <= 0 ? 0 : (int)Math.Max(0, Math.Min(100, Got * 100 / All)); } }
}

static class Loads {
  // null: nothing is being downloaded for this game
  public static Load Parse(string acf) {
    object d = J.Get(Vdf.Parse(acf), "AppState");
    var r = new Load {
      Id = J.Str(d, "appid"), Name = J.Str(d, "name"), All = J.Num(d, "BytesToDownload"), Got = J.Num(d, "BytesDownloaded")
    };
    if (r.Id == "" || r.Name == "") return null;
    long f = J.Num(d, "StateFlags");
    if ((f & 4) != 0 && (f & (256 | 512 | 1024)) == 0 || r.All <= 0 || r.Got >= r.All) return null;
    r.Paused = (f & 512) != 0 || (f & (256 | 1024)) == 0;
    return r;
  }
  static IEnumerable<string> Manifests() {
    if (!Stores.On("steam")) return new string[0];
    return SteamStore.Libraries(SteamStore.Root).Select(x => Path.Combine(x, "steamapps")).Where(Directory.Exists)
        .SelectMany(x => Directory.GetFiles(x, "appmanifest_*.acf")).ToList();
  }
  static string Text_(string f) {
    using (var s = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
        Encoding.UTF8)) return s.ReadToEnd();
  }
  public static List<Load> Now() {
    var r = new List<Load>();
    foreach (string f in Manifests())
      try {
        var x = Parse(Text_(f)); if (x != null) r.Add(x);
      } catch (Exception e) { if (!(e is IOException)) Log.Error("download", e); }
    r.AddRange(EpicMore.Downloads());
    return r.OrderBy(x => x.Paused).ThenBy(x => x.Name).ToList();
  }
  // Steam is downloading, checking or unpacking this game right now
  public static bool Working(string acf) {
    long f = J.Num(J.Get(Vdf.Parse(acf), "AppState"), "StateFlags");
    return (f & 512) == 0 && (f & (256 | 65536 | 131072 | 262144 | 524288 | 1048576 | 2097152 | 4194304)) != 0;
  }
  public static int Busy() {
    int n = Now().Count(x => !x.Paused);
    foreach (string f in Manifests()) try { if (Working(Text_(f))) n++; } catch (IOException) { }
    return n;
  }
  public static ListPage Page(Win w) {
    return new ListPage(w, L.T("loads.title"), L.T("loads.none"), 4, () => {
      var r = new Sheet {
        Under = Disk.Drives(), Lines = Now().Select(x => new Line { Icon = x.Paused ? "\uE769" : "\uE896", Title = x.Name,
        Note = L.T(x.Paused ? "loads.paused" : "loads.of", Disk.Say(x.Got), Disk.Say(x.All)), Side = x.Percent + "%",
        Part = x.Percent / 100.0, Do = () => Runner.Store(x.Epic ? "com.epicgames.launcher://downloads" : "steam://open/downloads") }).ToList()
      };
      if (Settings.Bool("afterLoads") && (r.Lines.Count > 0 || AfterLoads.What != ""))
        r.Lines.Add(new Line {
          Icon = "\uE7E8", Title = L.T("after.title"), Note = L.T("after.help"), Side = L.T("after." + AfterLoads.What + "."),
          Do = () => w.Show(Popup.Menu(L.T("after.title"), new[] { "", "sleep", "off" }.Select(k => new Entry {
            Text = L.T("after." + k + "."), Check = () => AfterLoads.What == k, Do = () => {
              AfterLoads.Set(w, k);
              var p = w.TopScreen as ListPage;
              if (p != null) p.Again();
            }
          })))
        });
      return r;
    });
  }
}

// ---------- free games ----------
class Gift { public string Id = "", Name = "", Shop = "", Url = ""; public DateTime Till; }

static class Gifts {
  static bool Slug(string s) { return Regex.IsMatch(s, @"^[a-z0-9][a-z0-9-]*(/[a-z0-9-]+)?$", Rx.Any); }
  static bool Time(string s, out DateTime t) {
    return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out t);
  }
  public static List<Gift> Epic(string json, DateTime now) {
    var r = new List<Gift>();
    foreach (object e in J.List(J.Parse(json), "data", "Catalog", "searchStore", "elements"))
      foreach (object set in J.List(e, "promotions", "promotionalOffers"))
        foreach (object o in J.List(set, "promotionalOffers")) {
      DateTime from, till;
      string id = J.Str(e, "id"), name = J.Str(e, "title").Trim();
      if (J.Str(o, "discountSetting", "discountPercentage") != "0" || !Time(J.Str(o, "startDate"), out from)
          || !Time(J.Str(o, "endDate"), out till) || from > now || till <= now || id == "" || name == ""
          || r.Any(x => x.Id == "epic" + id))
        continue;
      string slug = J.Str(e, "productSlug");
      if (!Slug(slug)) slug = J.Str(J.List(e, "catalogNs", "mappings").FirstOrDefault(), "pageSlug");
      slug = Regex.Replace(slug, "/home$", "");
      r.Add(new Gift {
        Id = "epic" + id, Name = name, Shop = "Epic Games", Till = till, Url = Slug(slug) && J.Str(e, "offerType") != "BUNDLE"
        ? "https://store.epicgames.com/p/" + slug : "https://store.epicgames.com/free-games"
      });
    }
    return r;
  }
  // On Steam a give-away is a discount of exactly 100%
  public static List<Gift> Steam(string json) {
    var r = new List<Gift>(); foreach (string x in Regex.Split(J.Str(J.Parse(json), "results_html"), "<a\\s+href=").Skip(1)) {
      var id = Regex.Match(x, "data-ds-appid=\"(\\d{1,10})\"");
      var n = Regex.Match(x, "class=\"title\">([^<]+)<");
      if (!id.Success || !n.Success || !x.Contains("data-price-final=\"0\"") || !x.Contains("data-discount=\"100\"")) continue;
      r.Add(new Gift {
        Id = "steam" + id.Groups[1].Value, Name = WebUtility.HtmlDecode(n.Groups[1].Value).Trim(), Shop = "Steam",
        Url = "https://store.steampowered.com/app/" + id.Groups[1].Value
      });
    }
    return r;
  }
  public static List<Gift> Now() {
    var r = new List<Gift>(); if (!Settings.Bool("gifts")) return r; const double fresh = 4 / 24.0;
    try {
      string s = Net.Cached("https://store-site-backend-static.ak.epicgames.com/freeGamesPromotions?locale=en-US",
          "gifts_epic.json", fresh);
      if (s != null) r.AddRange(Epic(s, DateTime.Now));
    } catch (Exception e) { Log.Error("free games, epic", e); }
    try {
      string s = Net.Cached("https://store.steampowered.com/search/results/?query&start=0&count=50&maxprice=free&specials=1&category1=998&infinite=1&l=english", "gifts_steam.json", fresh);
      if (s != null) r.AddRange(Steam(s));
    } catch (Exception e) { Log.Error("free games, steam", e); }
    return r;
  }
  public static ListPage Page(Win w) {
    return new ListPage(w, L.T("gifts.title"), L.T("gifts.none"), 0, () => new Sheet {
      Under = L.T("gifts.text"), Lines = Now().Select(x => new Line { Icon = "\uF133", Title = x.Name, Note = x.Shop,
      Side = x.Till == DateTime.MinValue ? "" : L.T("gifts.till", L.Date(x.Till, false)),
      Do = () => Runner.Web(x.Url) }).ToList()
    });
  }
}

// ---------- one page for all lists above ----------
class Line {
  public string Pic = "", Icon = "", Title = "", Note = "", Side = "", File = "";      // File: its own icon is shown
  public Game Game;
  public bool Dim;
  public bool? Box;                 // a box to tick
  public double Part = -1;
  public Action Do;
}
class Sheet { public string Under = ""; public double Part = -1; public List<Line> Lines = new List<Line>(); }

// Only the visible rows exist, so a list of a thousand achievements costs as much as a list of seven
class ListPage : Screen {
  // As a page of the top menu there is one row less: the menu stands above
  public bool Tab;
  bool dull;
  public override bool Tabs { get { return Tab; } }
  public override void Dull(bool on) { dull = on; Draw(); }
  int Seen { get { return Tab ? 6 : 7; } }
  double Top_ { get { return Tab ? 62 : 0; } }
  const double RowH = 98;
  readonly string title, none;
  readonly int every;
  readonly Func<Sheet> read;
  Sheet sheet;
  int sel, first, ask;
  DispatcherTimer timer;
  bool busy;
  public bool Closed;
  // every: read again after so many seconds, 0: only once
  public ListPage(Win w, string title, string none, int every, Func<Sheet> read) : base(w) {
    this.title = title; this.none = none; this.every = every; this.read = read;
  }
  public override string[] Hints {
    get {
      return sheet != null && sheet.Lines.Count > 0 && sheet.Lines[sel].Do != null ? new[] { "Ok|hint.open", "Back|hint.back" }
          : new[] { "Back|hint.back" };
    }
  }
  public override void Open() {
    Closed = false;
    Win.Back.Strength(.16);
    Draw();
    Read();
    if (every > 0 && !Ui.Still) {
      timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(every) };
      timer.Tick += (s, e) => { if (Win.WindowState != WindowState.Minimized) Read(); };
      timer.Start();
    }
  }
  public override string Heading { get { return title; } }
  public override string Voice {
    get {
      if (sheet == null) return "";
      if (sheet.Lines.Count == 0) return none;
      var x = sheet.Lines[Math.Min(sel, sheet.Lines.Count - 1)];
      return YakL.Voice.Join(x.Title, x.Side, x.Note);
    }
  }
  public override void Leave() { Closed = true; ask++; if (timer != null) timer.Stop(); timer = null; }
  public void Again() { Read(); }
  void Read() {
    if (busy) return; busy = true; Action<Sheet> show = s => { busy = false; if (Closed) return; Take(s); Draw(); Win.Hint(); };
    if (Ui.Still) { show(read()); return; }
    Work.Run("list", () => { Sheet s = new Sheet(); try { s = read(); } finally { Win.Later(() => show(s)); } });
  }
  // The chosen line stays chosen when a new list has it in another place: friends, downloads
  void Take(Sheet s) {
    var was = sheet != null && sel < sheet.Lines.Count ? sheet.Lines[sel] : null;
    sheet = s;
    if (was == null || sel < s.Lines.Count && s.Lines[sel].Title == was.Title) return;
    int k = s.Lines.FindIndex(x => x.Title == was.Title && (x.Game == null) == (was.Game == null));
    if (k >= 0) sel = k;
  }
  public string Chosen { get { return sheet != null && sel < sheet.Lines.Count ? sheet.Lines[sel].Title : ""; } }
  void Draw() {
    int me = ++ask;
    Children.Clear();
    double w = Math.Min(1300, Win.W - Win.Side * 2);
    Children.Add(Ui.At(Ui.Say(title, 40, Theme.Ink, true), Win.Side, 40 + Top_));
    var under = Ui.Say(sheet == null ? "" : sheet.Under, 18, Theme.Dim);
    under.MaxWidth = w;
    Children.Add(Ui.At(under, Win.Side, 98 + Top_));
    if (sheet == null || sheet.Lines.Count == 0) {
      Children.Add(Ui.At(Ui.Wrap(sheet == null ? L.T("list.wait") : none, 22, Theme.Dim, Math.Min(w, 800)), Win.Side, 170 + Top_));
      return;
    }
    var l = sheet.Lines;
    sel = Math.Max(0, Math.Min(l.Count - 1, sel));
    first = Math.Max(0, Math.Min(Math.Max(0, l.Count - Seen), Math.Max(sel - Seen + 1, Math.Min(first, sel))));
    for (int k = first; k < Math.Min(l.Count, first + Seen); k++) {
      int at = k;
      var b = Row(l[k], k == sel && !dull, w, me);
      Ui.Click(b, () => { sel = at; Draw(); Do(Act.Ok); }, () => { if (sel != at) { sel = at; Draw(); Win.Hint(); } });
      Children.Add(Ui.At(b, Win.Side, 142 + Top_ + (k - first) * RowH));
    }
    if (l.Count > Seen) {
      double all = Seen * RowH - 8, h = Math.Max(40, all * Seen / l.Count);
      Children.Add(Ui.At(new Border {
        Width = 4, Height = h, CornerRadius = new CornerRadius(2), Background = Theme.Hover
      }, Win.Side + w + 14, 142 + Top_ + (all - h) * first / Math.Max(1, l.Count - Seen)));
    }
  }
  Border Row(Line x, bool on, double w, int me) {
    var c = new Canvas { Width = w, Height = RowH - 8 };
    var pic = new Border {
      Width = 58, Height = 58, CornerRadius = new CornerRadius(9), Background = Theme.Hover,
      Child = Ui.Icon(x.Icon == "" ? "\uE7FC" : x.Icon, 24, Theme.Dim), Opacity = x.Dim ? .75 : 1
    };
    c.Children.Add(Ui.At(pic, 16, 16));
    if (x.Pic != "" || x.Game != null || x.File != "")
      Loader.Ask(Win.Dispatcher, () => me == ask, () => x.File != "" ? Pictures.FileIcon(x.File) : x.Game != null
          ? Pictures.Cover(x.Game, 300) : Pictures.Load(Pictures.Web(x.Pic, false), 64), i => {
        if (i == null) return;
        if (x.File != "") { pic.Child = new Image { Source = i, Width = 34, Height = 34 }; return; }
        var q = new ImageBrush(i) { Stretch = Stretch.UniformToFill };
        q.Freeze();
        pic.Background = q;
        pic.Child = null;
      }, true);
    var side = x.Box == null ? Ui.Say(x.Side, 18, Theme.Dim) : Ui.Icon(x.Box.Value ? "\uE73A" : "\uE739", 22, x.Box.Value ? Theme.Accent
        : Theme.Dim);
    side.Measure(new Size(400, 60));
    double room = w - 92 - side.DesiredSize.Width - 50;
    c.Children.Add(Ui.At(side, w - side.DesiredSize.Width - 24, 32));
    var t = Ui.Say(x.Title, 21, x.Dim ? Theme.Dim : Theme.Ink, true);
    t.MaxWidth = room;
    double more = (Ui.Factor - 1) * 20;      // larger letters need more room between the two lines
    c.Children.Add(Ui.At(t, 92, x.Note == "" ? 30 - more : 14 - more));
    var n = Ui.Say(x.Note, 17, Theme.Dim);
    n.MaxWidth = room;
    c.Children.Add(Ui.At(n, 92, 45 + more / 3));
    if (x.Part >= 0) {
      c.Children.Add(Ui.At(new Border {
        Width = w - 116, Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.Hover
      }, 92, 76));
      c.Children.Add(Ui.At(new Border {
        Width = Math.Max(4, (w - 116) * Math.Min(1, x.Part)), Height = 4, CornerRadius = new CornerRadius(2),
        Background = Theme.Accent
      }, 92, 76));
    }
    return new Border {
      Child = c, Width = w, Height = RowH - 8, CornerRadius = new CornerRadius(14), Background = Theme.Panel,
      BorderThickness = new Thickness(3), BorderBrush = on ? Theme.Accent : Theme.Panel
    };
  }
  public override bool Do(Act a) {
    int step = a == Act.Down ? 1 : a == Act.Up ? -1 : a == Act.PageDown ? Seen : a == Act.PageUp ? -Seen : 0;
    if (Tab && a == Act.Up && sel == 0) return false;
    if (step != 0) {
      if (sheet != null && sheet.Lines.Count > 0) {
        sel = Math.Max(0, Math.Min(sheet.Lines.Count - 1, sel + step)); Draw(); Win.Hint();
      }
      return true;
    }
    if (a == Act.Ok) {
      if (sheet != null && sel < sheet.Lines.Count && sheet.Lines[sel].Do != null) sheet.Lines[sel].Do(); return true;
    }
    if (Tab) { if (a == Act.Back) Win.GoTab("home"); return a == Act.Back || a == Act.Menu || a == Act.Search; }
    return a != Act.Back;
  }
}
}
