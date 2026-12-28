// What Steam's public pages know about a game: art, description, trailer, news. No account and no key needed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace YakL {

class Facts {
  public string About = "", Developer = "", Released = "", Genres = "", Score = "", Movie = "";
  public List<string> Shots = new List<string>();
}
class Marks { public string Word = ""; public int Percent; public long Count; }      // what the players say in Steam
// Name: the title as the makers have written it, before a translation
class NewsItem { public string Title = "", Name = "", Body = "", Full = "", Url = ""; public DateTime Date; public int Kind; }

// Texts that Steam has only in English are translated by Google, when another language is chosen
static class Tongue {
  static readonly Regex English = new Regex(@"\b(the|and|of|to|with|your|you|for|is|are|in|on|we|this|that|now|new|from)\b", Rx.Any);
  public static bool Need(string s, string code) {
    if (string.IsNullOrWhiteSpace(s) || code == "en") return false;
    int own = 0, letters = 0;
    foreach (char c in s) {
      if (!char.IsLetter(c)) continue;
      letters++;
      if (code == "zh" ? c >= 0x4E00 && c <= 0x9FFF : c >= 0x400 && c <= 0x52F) own++;
    }
    if (letters < 3) return false;
    if (code == "ru" || code == "uk" || code == "zh") return own * 5 < letters;
    int hits = English.Matches(s).Count;
    return hits > 1 && hits * 14 > s.Split(' ').Length;
  }
  public static bool On { get { return Settings.Bool("translate"); } }
  // A long text goes in parts, with as many lines in the answer as in the question. null: not (or not whole) translated
  public static string Long(string text, bool ask) {
    var r = new List<string>();
    var part = new List<string>();
    var all = text.Split('\n').Select(x => x.Trim()).Where(x => x != "").ToList();
    for (int k = 0; k < all.Count; k++) {
      part.Add(all[k]);
      if (k + 1 < all.Count && part.Sum(x => x.Length) + all[k + 1].Length < 1500) continue;
      var t = Rows(part, ask);
      if (t == null) return null;
      r.AddRange(t);
      part.Clear();
    }
    return string.Join("\n", r);
  }
  static string Sign(string s) { return s.StartsWith("# ") || s.StartsWith("• ") ? s.Substring(0, 2) : ""; }
  static List<string> Rows(List<string> l, bool ask) {
    string bare = string.Join("\n", l.Select(x => x.Substring(Sign(x).Length)));
    if (!Need(bare, L.Code)) return l.ToList();
    string t = To(bare, ask);
    if (t == bare) return null;
    var a = t.Split('\n').Select(x => x.Trim()).ToList();
    if (a.Count == l.Count) return a.Select((x, k) => Sign(l[k]) + x).ToList();
    if (l.Count == 1) return new List<string> { Sign(l[0]) + string.Join(" ", a) };
    var one = Rows(l.Take(l.Count / 2).ToList(), ask);
    var two = one == null ? null : Rows(l.Skip(l.Count / 2).ToList(), ask);
    return two == null ? null : one.Concat(two).ToList();
  }
  // ask: false gives only what was translated before
  public static string To(string s, bool ask) {
    if (!Settings.Bool("translate") || !Need(s, L.Code)) return s;
    string q = Uri.EscapeDataString(s), name = "tr_" + L.Code + "_" + Text.Hash(s).ToString("x8") + Text.Hash(s + "+").ToString("x8") + ".json";
    string j = Net.Had(name);
    if (j == null && ask && q.Length < 7000 && !Busy) {
      j = Net.Cached("https://" + Host + "/translate_a/single?client=gtx&sl=auto&tl=" + (L.Code == "zh" ? "zh-CN" : L.Code)
          + "&dt=t&q=" + q, name, 3650);
      if (j != null) Rest(0); else if (Net.Resting(Host)) Rest(times + 1);
    }
    if (j == null) return s;
    string r = Parse(j);
    if (r != "") return r;
    Net.Drop(name);
    return s;
  }
  // Google refuses when it is asked too often. Then it is left alone: 10 minutes, half an hour, an hour and a half, six hours
  const string Host = "translate.googleapis.com";
  static DateTime until = DateTime.MinValue;
  static int times = -1;
  static string RestFile { get { return Path.Combine(Paths.Cache, "translator.txt"); } }
  public static int Minutes(int n) { return n <= 1 ? 10 : n == 2 ? 30 : n == 3 ? 90 : 360; }
  public static bool Busy {
    get {
      if (times < 0) {
        times = 0;
        try {
          var a = File.ReadAllText(RestFile).Split('|');
          times = Math.Max(0, Math.Min(9, int.Parse(a[0], CultureInfo.InvariantCulture)));
          until = new DateTime(long.Parse(a[1], CultureInfo.InvariantCulture), DateTimeKind.Utc);
          if (until > DateTime.UtcNow.AddHours(7)) until = DateTime.MinValue;
        } catch { }
      }
      return DateTime.UtcNow < until;
    }
  }
  static void Rest(int n) {
    if (n == 0 && times <= 0) return;
    times = n;
    until = n == 0 ? DateTime.MinValue : DateTime.UtcNow.AddMinutes(Minutes(n));
    try {
      if (n == 0) File.Delete(RestFile);
      else File.WriteAllText(RestFile, n.ToString(CultureInfo.InvariantCulture) + "|" + until.Ticks.ToString(CultureInfo.InvariantCulture));
    } catch { }
  }
  // [[["translated","original",...],...],...]
  public static string Parse(string j) {
    try {
      var all = J.List(J.Parse(j)).FirstOrDefault();
      return string.Concat(J.List(all).Select(x => Convert.ToString(J.List(x).FirstOrDefault()))).Trim();
    } catch { return ""; }
  }
}

static class Online {
  public static string Cdn { get { return "https://shared.steamstatic.com/store_item_assets/"; } }

  // Games from other stores are looked up by name. Only an exact match counts: wrong art is worse than none
  public static string AppId(Game g) {
    if (g.AppId != "" || g.OwnSteamId == "0" || g.IsApp || g.Store == "demo" || g.Rom != "") return g.AppId;
    string s = Search(g.Title);
    if (s == null) return "";
    try {
      string id = Match(s, g.Title), dir = id == "" ? FullName(g) : "";
      if (dir != "") {
        id = Match(s, dir);
        if (id == "") { s = Search(dir); if (s != null) id = Match(s, dir); }
      }
      if (id != "") g.SteamId = id;
      return id;
    } catch (Exception e) { Log.Error("find", e); return ""; }
  }
  static string Search(string name) {
    return Net.Cached("https://store.steampowered.com/api/storesearch/?l=english&cc=US&term=" + Uri.EscapeDataString(name),
        "find_" + name + ".json", 30);
  }
  // "Hela" lies in the folder "Hela of Mice Magic": the folder has the full name
  public static string FullName(Game g) {
    string dir = Path.GetFileName((g.Dir ?? "").TrimEnd('\\')) ?? "", n = Text.Norm(g.Title), d = Text.Norm(dir);
    return n.Length > 2 && d.Length > n.Length && d.StartsWith(n, StringComparison.Ordinal) ? dir : "";
  }
  public static string Match(string json, string name) {
    string n = Text.Norm(name); if (n == "") return "";
    var l = J.List(J.Parse(json), "items").Select(x => new { Id = J.Str(x, "id"), N = Text.Norm(J.Str(x, "name")) }).ToList();
    var hit = l.FirstOrDefault(x => x.N == n);
    if (hit == null) {
      var tail = new Regex("(definitiveedition|gameoftheyearedition|goty|completeedition|deluxeedition|ultimateedition|standardedition|specialedition|enhancededition|remastered)$");
      string cut = tail.Replace(n, "");
      hit = l.FirstOrDefault(x => tail.Replace(x.N, "") == cut);
    }
    return hit == null ? "" : hit.Id;
  }

  // Everything known about a game stays in memory: the page is drawn whole at once
  static readonly Dictionary<string, Facts> known = new Dictionary<string, Facts>();
  static string KeyOf(Game g) { return (g.AppId != "" ? g.AppId : g.Id) + "_" + L.Code; }
  public static Facts Of(Game g) {
    var f = Ask(g);
    if (f == null) return null;
    f.About = Tongue.To(f.About, true);
    lock (known) known[KeyOf(g)] = f;
    return f;
  }
  public static void Forget() { lock (known) known.Clear(); lock (done) done.Clear(); }
  // Only from memory and disk, never from the network
  public static Facts Peek(Game g) {
    Facts f;
    lock (known) if (known.TryGetValue(KeyOf(g), out f)) return f;
    string s = g.AppId == "" ? null : Net.Had("app_" + g.AppId + "_" + L.Steam + ".json");
    if (s == null) return null;
    try { f = ParseFacts(s, g.AppId); } catch { return null; }
    if (f == null) return null;
    f.About = Tongue.To(f.About, false);
    lock (known) known[KeyOf(g)] = f;
    return f;
  }
  // Descriptions, screenshots and news of installed games are loaded beforehand. Not too fast: Steam does not like haste
  static readonly object ahead = new object();
  static readonly HashSet<string> done = new HashSet<string>();
  public static void Ahead(List<Game> games) {
    lock (ahead) {
      var l = games.Where(g => !g.IsApp && g.Store != "demo").OrderByDescending(g => g.LastTime).Take(200).ToList();
      Func<bool> stop = () => !Net.Allowed || Runner.Now != null;
      foreach (var g in l) {
        if (stop()) return;
        if (done.Contains(KeyOf(g))) continue;
        bool had = Peek(g) != null;
        Of(g);
        if (!had) System.Threading.Thread.Sleep(1200);
      }
      int fed = 0;
      foreach (var g in l.Take(40)) {
        if (stop() || Metered.Now) return;
        if (!done.Add(KeyOf(g))) continue;
        var f = Peek(g);
        if (f != null) foreach (string u in f.Shots) { if (stop()) return; try { Pictures.Web(u, true); } catch { } }
        if (++fed <= 12) News(g);      // the translator does not like haste either
        Pace(g);
        Mark(g);
        Addons.Of(g);
        System.Threading.Thread.Sleep(800);
      }
    }
  }
  // ---------- how long people play it ----------
  // Reviews in Steam say how many minutes their authors have played. Those who have not opened the game for two weeks are
  // mostly done with it, and the middle one of them is what an ordinary player spends. Only this number is kept
  public static int Middle(IEnumerable<long[]> l, long now) {
    var m = l.Where(x => x[0] > 0 && x[1] > 0 && now - x[1] > 14 * 86400).Select(x => x[0]).OrderBy(x => x).ToList();
    return m.Count < 20 ? 0 : (int)Math.Min(int.MaxValue, m[(m.Count - 1) / 2]);
  }
  static string PaceFile(string id) { return "pace_" + id + ".txt"; }
  // Minutes, 0: unknown
  public static int PeekPace(Game g) {
    int n;
    string s = g.AppId == "" ? null : Net.Had(PaceFile(g.AppId));
    return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : 0;
  }
  public static int Pace(Game g) {
    string id = AppId(g);
    if (id == "") return 0;
    string f = Path.Combine(Paths.Cache, "web", PaceFile(id));
    if (File.Exists(f) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays < 30 || !Net.Allowed) return PeekPace(g);
    var l = new Dictionary<string, long[]>();
    string next = "*";
    try {
      for (int k = 0; k < 3 && next != ""; k++) {
        object r = J.Get(J.Parse(Net.Get("https://api.steampowered.com/IUserReviewsService/GetAppReviews/v1/?filter=recent&language=all"
            + "&purchase_type=all&num_per_page=100&appid=" + id + "&cursor=" + Uri.EscapeDataString(next))), "response");
        var part = J.List(r, "reviews");
        foreach (var x in part)
          l[J.Str(x, "recommendationid")] = new[] { J.Num(x, "author", "playtime_forever"), J.Num(x, "author", "last_played") };
        string was = next;
        next = part.Count < 100 ? "" : J.Str(r, "cursor");
        if (next == was) next = "";
      }
    } catch (System.Net.WebException e) { Log.Write("play time " + id + ": " + e.Message); return PeekPace(g); }
    catch (Exception e) { Log.Error("play time " + id, e); return PeekPace(g); }
    int n = Middle(l.Values, Library.Unix(DateTime.UtcNow));
    Net.Keep(f, Encoding.ASCII.GetBytes(n.ToString(CultureInfo.InvariantCulture)));
    return n;
  }
  // ---------- the mark of the players, in the words of Steam ----------
  static string MarkFile(string id) { return "mark_" + id + "_" + L.Steam + ".txt"; }
  public static Marks ParseMark(string json) {
    object q = J.Get(J.Parse(json), "query_summary");
    long all = J.Num(q, "total_reviews"), up = J.Num(q, "total_positive");
    string word = J.Str(q, "review_score_desc").Replace("|", " ").Trim();
    return all < 10 || up < 0 || up > all || word == "" ? null : new Marks { Word = word, Percent = (int)(up * 100 / all), Count = all };
  }
  public static Marks ReadMark(string s) {
    var a = (s ?? "").Split('|');
    int p;
    long n;
    return a.Length == 3 && int.TryParse(a[0], out p) && long.TryParse(a[1], out n) && n > 0 && a[2] != ""
        ? new Marks { Percent = p, Count = n, Word = a[2] } : null;
  }
  public static Marks PeekMark(Game g) { return g.AppId == "" ? null : ReadMark(Net.Had(MarkFile(g.AppId))); }
  public static Marks Mark(Game g) {
    string id = AppId(g);
    if (id == "") return null;
    string f = Path.Combine(Paths.Cache, "web", MarkFile(id));
    if (File.Exists(f) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays < 7 || !Net.Allowed) return PeekMark(g);
    try {
      var m = ParseMark(Net.Get("https://store.steampowered.com/ajaxappreviews/" + id
          + "?json=1&language=all&purchase_type=all&num_per_page=1&l=" + L.Steam));
      Net.Keep(f, new UTF8Encoding(false).GetBytes(m == null ? "" : m.Percent.ToString(CultureInfo.InvariantCulture) + "|"
          + m.Count.ToString(CultureInfo.InvariantCulture) + "|" + m.Word));
      return m;
    } catch (System.Net.WebException e) { Log.Write("mark " + id + ": " + e.Message); }
    catch (Exception e) { Log.Error("mark " + id, e); }
    return PeekMark(g);
  }
  static Facts Ask(Game g) {
    string id = AppId(g);
    if (id == "") { var own = StoreArt.Of(g); return own == null ? null : own.Facts; }
    string s = Net.Cached("https://store.steampowered.com/api/appdetails?appids=" + id + "&l=" + L.Steam, "app_" + id + "_"
        + L.Steam + ".json", 14);
    if (s == null) return null;
    try { return ParseFacts(s, id); } catch (Exception e) { Log.Error("facts " + id, e); return null; }
  }
  public static Facts ParseFacts(string s, string id) {
    object d = J.Get(J.Parse(s), id, "data"); if (d == null) return null;
    var f = new Facts {
      About = Text.Plain(J.Str(d, "short_description")), Developer = string.Join(", ", J.List(d, "developers")
      .Select(Convert.ToString)), Released = J.Str(d, "release_date", "date"), Genres = string.Join(", ", J.List(d, "genres")
      .Take(3).Select(x => J.Str(x, "description"))), Score = J.Str(d, "metacritic", "score")
    };
    f.Shots = J.List(d, "screenshots").Take(10).Select(x => J.Str(x, "path_full")).Where(Steamy).ToList();
    var m = J.List(d, "movies").Select(x => new {
      N = J.Str(x, "name"), U = J.Str(x, "hls_h264")
    }).Where(x => Steamy(x.U) && x.U.Contains(".m3u8")).ToList();
    var best = m.FirstOrDefault(x => x.N.IndexOf("gameplay", StringComparison.OrdinalIgnoreCase) >= 0) ?? m.FirstOrDefault();
    f.Movie = best == null ? "" : best.U;
    return f;
  }
  public static bool Steamy(string u) {
    return Regex.IsMatch(u ?? "", @"^https://[\w.-]+\.steamstatic\.com/[\w./%-]+(\?[\w=&]*)?$") && !u.Contains("..");
  }

  public static List<NewsItem> News(Game g) {
    var r = new List<NewsItem>(); string id = AppId(g); if (id == "") return r;
    // Steam gives the news in the language of the player when the developer has translated them
    string s = Net.Cached("https://store.steampowered.com/events/ajaxgetadjacentpartnerevents/?count_before=0&count_after=15&l=" + L.Steam
        + "&appid=" + id, "events_" + id + "_" + L.Steam + ".json", .25);
    return s == null ? r : ParseNews(s, id, true);
  }
  public static List<NewsItem> PeekNews(Game g) {
    string s = g.AppId == "" ? null : Net.Had("events_" + g.AppId + "_" + L.Steam + ".json");
    return s == null ? new List<NewsItem>() : ParseNews(s, g.AppId, false);
  }
  public static List<NewsItem> ParseNews(string s, string id, bool ask) {
    var r = new List<NewsItem>();
    try {
      foreach (var x in J.List(J.Parse(s), "events")) {
        long at = J.Num(x, "rtime32_start_time");
        string gid = J.Str(x, "gid"), title = J.Str(x, "announcement_body", "headline");
        if (at <= 0 || Library.FromUnix(at) > DateTime.Now.AddHours(1) || !Regex.IsMatch(gid, @"^\d+$")) continue;
        var n = new NewsItem {
          Title = Regex.Replace(title == "" ? J.Str(x, "event_name") : title, @"\s+", " ").Trim(), Date = Library.FromUnix(at),
          Full = Pages(J.Str(x, "announcement_body", "body")), Kind = (int)J.Num(x, "event_type"),
          Url = "https://store.steampowered.com/news/app/" + id + "/view/" + gid
        };
        n.Name = n.Title;
        n.Body = Regex.Replace(n.Full, @"(^|\n)# ", "$1").Replace("\n", " ");
        if (n.Body.Length > 420) n.Body = n.Body.Substring(0, Math.Max(300, n.Body.LastIndexOf(' ', 420))).TrimEnd() + "…";
        if (n.Title != "") r.Add(n);
      }
      // Updates of the game first, discounts (20) only when there is nothing else
      r = r.OrderBy(n => n.Kind >= 12 && n.Kind <= 14 ? 0 : n.Kind == 20 ? 2 : 1).ThenByDescending(n => n.Date).Take(6)
          .OrderByDescending(n => n.Date).ToList();
      // All titles and beginnings go together: one or two questions for a game
      if (!Tongue.On || L.Code == "en") return r;
      var need = r.Where(n => Tongue.Need(n.Title + " " + n.Body, L.Code)).ToList();
      if (need.Count == 0) return r;
      string t = Tongue.Long(string.Join("\n", need.Select(n => n.Title + "\n" + (n.Body == "" ? "…" : n.Body))), ask);
      var a = t == null ? new string[0] : t.Split('\n');
      if (a.Length == need.Count * 2) for (int k = 0; k < need.Count; k++) { need[k].Title = a[k * 2]; need[k].Body = a[k * 2 + 1]; }
    } catch (Exception e) { Log.Error("news", e); }
    return r;
  }
  // The text of the news with its headings and points, one paragraph in a line
  public static string Pages(string s) {
    s = (s ?? "").Replace("\r", "");
    s = Regex.Replace(s, @"\[(img|previewyoutube|video)[^\]]*\].*?\[/\1\]", "\n", Rx.Any | RegexOptions.Singleline);
    s = Regex.Replace(s, @"\[h\d\](.*?)\[/h\d\]", m => "\n# " + m.Groups[1].Value.Replace("\n", " ").Trim() + "\n", Rx.Any | RegexOptions.Singleline);
    s = Regex.Replace(s, @"\[\*\]\s*", "\n• ");
    s = Regex.Replace(s, @"\[/?(p|list|olist|/\*|quote|tr|table|hr)\b[^\]]*\]", "\n", Rx.Any);
    s = s.Replace("[/*]", "\n");
    var r = s.Split('\n').Select(x => Clean(x).Replace("\n", " ").Trim()).Where(x => x != "" && x != "#" && x != "•").ToList();
    return string.Join("\n", r);
  }
  public static string Clean(string s) {
    s = Regex.Replace(s ?? "", @"\{STEAM_CLAN_IMAGE\}[^\s\[]*", " ");
    s = Regex.Replace(s, @"\[img\].*?\[/img\]", " ", Rx.Any | RegexOptions.Singleline);
    s = Regex.Replace(s, @"\[\*\]", "• ");
    s = Regex.Replace(s, @"\[/?[a-z][^\]]*\]", " ", Rx.Any);
    s = Regex.Replace(s, @"https?://\S+", ""); return Regex.Replace(Text.Plain(s), @"[ ]{2,}", " ").Trim();
  }

  // ---------- art ----------
  // Order: the user's own picture, Steam's local cache (works offline), the network. kind: cover, hero, logo
  public static string Local(Game g, string kind) {
    foreach (string e in new[] { ".png", ".jpg" }) {
      string f = Path.Combine(Paths.Art, Paths.Safe(g.Id), kind + e); if (File.Exists(f)) return f;
    }
    if (g.Store == "steam" || g.Store == "steamown") {
      string f = SteamStore.Grid(g.Store == "steam" ? g.SteamId : g.Id.Substring(9), kind); if (f != null) return f;
    }
    if (g.Rom != "" && kind == "cover" && g.OwnSteamId == "") return EmuStore.Cover(g);
    if (g.AppId == "") return StoreArt.Local(g, kind);
    string at = Path.Combine(Paths.Cache, "art", g.AppId + "_" + kind + (kind == "logo" ? ".png" : ".jpg"));
    if (File.Exists(at)) return at;
    return FromSteam(g.AppId, kind) ?? StoreArt.Local(g, kind);
  }
  static readonly Dictionary<string, string[]> Files = new Dictionary<string, string[]> { {
    "cover", new[] { "library_600x900.jpg", "library_capsule.jpg" }
  }, { "hero", new[] { "library_hero.jpg" } }, { "logo", new[] { "logo.png" } } };
  static string FromSteam(string id, string kind) {
    string root = SteamStore.Root;
    if (root == "") return null;
    string dir = Path.Combine(root, @"appcache\librarycache"), sub = Path.Combine(dir, id);
    foreach (string n in Files[kind]) {
      string f = Path.Combine(dir, id + "_" + n); if (File.Exists(f)) return f;      // old Steam layout
      if (Directory.Exists(sub))
        try { f = Directory.GetFiles(sub, n, SearchOption.AllDirectories).FirstOrDefault(); if (f != null) return f; } catch { }
    }
    return null;
  }
  // Downloads what is missing. Returns true when something new appeared
  public static bool Fetch(Game g) {
    if (g.IsApp || g.Store == "demo") return false;
    if (g.Rom != "" && g.OwnSteamId == "") return EmuStore.Fetch(g);
    string before = g.AppId, id = AppId(g);
    if (!Net.Allowed) return false;
    if (id == "") return StoreArt.Fetch(g);
    var need = new[] { "cover", "hero", "logo" }.Where(k => Local(g, k) == null).ToList();
    if (need.Count == 0) return before != id;
    string none = Path.Combine(Paths.Cache, "art", id + ".none");
    if (File.Exists(none) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(none)).TotalDays < 7) return StoreArt.Fetch(g);
    string q = "{\"ids\":[{\"appid\":" + id + "}],\"context\":{\"language\":\"english\",\"country_code\":\"US\"},"
        + "\"data_request\":{\"include_assets\":true}}";
    string s = Net.Cached("https://api.steampowered.com/IStoreBrowseService/GetItems/v1?input_json=" + Uri.EscapeDataString(q),
        "assets_" + id + ".json", 30);
    object a = null;
    try {
      if (s != null) a = J.Get(J.List(J.Parse(s), "response", "store_items").FirstOrDefault(), "assets");
    } catch (Exception e) { Log.Error("assets", e); }
    string form = J.Str(a, "asset_url_format"), plain = "steam/apps/" + id + "/"; bool any = false;
    foreach (string k in need) {
      var urls = new List<string>();
      if (k != "logo" && form != "")
        foreach (string n in k == "cover" ? new[] { "library_capsule_2x", "library_capsule" }
            : new[] { "library_hero_2x", "library_hero" }) {
          string v = J.Str(a, n); if (v != "" && !v.Contains("..")) urls.Add(Cdn + form.Replace("${FILENAME}", v));
        }
      if (k == "cover") urls.Add(Cdn + plain + "library_600x900.jpg");
      if (k == "hero") urls.Add(Cdn + plain + "library_hero.jpg");
      if (k == "logo") { urls.Add(Cdn + plain + "logo_2x.png"); urls.Add(Cdn + plain + "logo.png"); }
      foreach (string u in urls) try {
        byte[] b = Net.Bytes(u);
        if (!Pictures.Good(b)) continue;
        string f = Path.Combine(Paths.Cache, "art", id + "_" + k + (k == "logo" ? ".png" : ".jpg"));
        any |= Net.Keep(f, b);
        break;
      }
      // no answer at all is not the same as "no such picture"
      catch (System.Net.WebException e) { if (e.Response == null) return any; }
    }
    if (!any) try { Directory.CreateDirectory(Path.GetDirectoryName(none)); File.WriteAllText(none, ""); } catch { }
    return StoreArt.Fetch(g) || any;
  }
}

// Background trailers. Steam gives them as short pieces (HLS), picture and sound apart; they are joined into one small mp4
static class Trailer {
  static string Dir { get { return Path.Combine(Paths.Cache, "trailers"); } }
  static readonly object gate = new object();
  const long Most = 90L << 20;
  public static string Have(string id) {
    string f = Path.Combine(Dir, id + ".mp4"); return id != "" && File.Exists(f) ? f : null;
  }
  static void No(string id) {
    try { Directory.CreateDirectory(Dir); File.WriteAllText(Path.Combine(Dir, id + ".none"), ""); } catch { }
  }
  public static void Bad(string f) { try { File.Delete(f); No(Path.GetFileNameWithoutExtension(f)); } catch { } }
  // wanted: is this game still selected? If not, the download stops
  public static string Get(Game g, Func<bool> wanted) {
    string id = Online.AppId(g);
    if (id == "") return null;
    string f = Have(id);
    if (f != null) { try { File.SetLastWriteTimeUtc(f, DateTime.UtcNow); } catch { } return f; }
    if (!Net.Allowed || Metered.Now || !Room(Dir)) return null;
    lock (gate) {
      if (!wanted()) return null;
      f = Have(id);
      if (f != null) return f;
      string none = Path.Combine(Dir, id + ".none"), part = Path.Combine(Dir, id + ".part");
      if (File.Exists(none) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(none)).TotalDays < 14) return null;
      var facts = Online.Of(g); if (facts == null) return null; if (facts.Movie == "") { No(id); return null; }
      try {
        Directory.CreateDirectory(Dir);
        string master = facts.Movie, bare = master.Split('?')[0], at = bare.Substring(0, bare.LastIndexOf('/') + 1),
            list = Hls.Variant(Net.Get(master), Settings.Bool("sharpArt") ? 1080 : 720);
        if (list == null) { No(id); return null; }
        string head, text = Net.Get(master), voice = Hls.Sound(text), head2 = "";
        var parts = Hls.Plan(Net.Get(at + list), 60, out head);
        if (parts.Count == 0) { No(id); return null; }
        var tones = voice == null ? new List<string>() : Hls.Plan(Net.Get(at + voice), 60, out head2);
        Func<string, string> under = x => at + (x.Contains("/") ? x.Substring(0, x.LastIndexOf('/') + 1) : "");
        string sub = under(list), sub2 = voice == null ? "" : under(voice);
        long shift = -1, shift2 = -1;
        bool ok = false;
        try {
          using (var o = File.Create(part)) {
            byte[] b = Net.Bytes(sub + head), both = tones.Count == 0 ? null : Hls.Join(b, Net.Bytes(sub2 + head2));
            uint track = Hls.TrackOf(b), seq = 0;
            if (both == null) tones.Clear(); else b = both;
            o.Write(b, 0, b.Length);
            for (int k = 0; k < parts.Count; k++) {
              if (!wanted()) return null;
              b = Hls.Shift(Net.Bytes(sub + parts[k]), ref shift);
              if (b == null) { No(id); return null; }
              Hls.Mark(b, track, ref seq);
              o.Write(b, 0, b.Length);
              if (k < tones.Count) {
                b = Hls.Shift(Net.Bytes(sub2 + tones[k]), ref shift2);
                if (b != null) { Hls.Mark(b, track + 1, ref seq); o.Write(b, 0, b.Length); }
              }
              if (o.Length > Most) break;
            }
          }
          f = Path.Combine(Dir, id + ".mp4"); File.Move(part, f); ok = true;
        } finally { if (!ok) try { File.Delete(part); } catch { } }
        Trim(f); return f;
      } catch (Exception e) { Log.Error("trailer " + g.Title, e); return null; }
    }
  }
  // A nearly full disk: the last gigabytes are worth more than a video
  static bool Room(string dir) {
    try { return new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace > 2L << 30; } catch { return true; }
  }
  public static void Trim(string keep) {
    if (!Directory.Exists(Dir)) return; long room = Math.Max(0, (long)Settings.Int("trailerCacheMb")) << 20, sum = 0;
    foreach (var x in new DirectoryInfo(Dir).GetFiles("*.mp4").OrderByDescending(x => x.FullName == keep)
        .ThenByDescending(x => x.LastWriteTimeUtc)) {
      sum += x.Length; if (sum > room && x.FullName != keep) try { x.Delete(); } catch { }
    }
  }
  public static long Size() {
    try { return Directory.Exists(Dir) ? new DirectoryInfo(Dir).GetFiles("*.mp4").Sum(x => x.Length) : 0; } catch { return 0; }
  }
  public static void Clear() {
    try { if (Directory.Exists(Dir)) foreach (string f in Directory.GetFiles(Dir)) try { File.Delete(f); } catch { } } catch { }
  }
}

// A connection that is paid by the megabyte: a phone as a modem, or a network marked so in Windows
static class Metered {
  [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("DCB00008-570F-4A9B-8D69-199FDBA5723B"),
      System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
  interface ICost { [System.Runtime.InteropServices.PreserveSig] int GetCost(out uint cost, IntPtr address); }
  static DateTime at = DateTime.MinValue;
  static bool last;
  // Windows' own marks: 2 fixed plan, 4 by the megabyte, then: over the limit, roaming
  public static bool Paid(uint cost) { return (cost & (2 | 4 | 0x10000 | 0x40000)) != 0; }
  public static bool Now {
    get {
      if ((DateTime.UtcNow - at).TotalSeconds < 60) return last;
      object o = null;
      try {
        uint c;
        o = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
        last = ((ICost)o).GetCost(out c, IntPtr.Zero) == 0 && Paid(c);
        if (last) Log.Write("metered connection: trailers are not downloaded");
      } catch (Exception e) { last = false; Log.Error("connection cost", e); }
      finally { if (o != null) System.Runtime.InteropServices.Marshal.ReleaseComObject(o); }
      at = DateTime.UtcNow;
      return last;
    }
  }
}

static class Hls {
  static bool Name(string s) { return Regex.IsMatch(s, @"^\w[\w./-]*$") && !s.Contains("..") && !s.Contains("//"); }
  // The sharpest H.264 stream not higher than the limit: every Windows can play it
  public static string Variant(string m, int max) {
    string best = null; int top = 0; var a = m.Replace("\r", "").Split('\n');
    for (int k = 0; k + 1 < a.Length; k++) {
      var r = Regex.Match(a[k], @"^#EXT-X-STREAM-INF:.*avc1.*RESOLUTION=\d+x(\d{2,4})\b");
      int h;
      string n = a[k + 1].Trim().Split('?')[0];
      if (r.Success && int.TryParse(r.Groups[1].Value, out h) && h <= max && h > top && Name(n)) { top = h; best = n; }
    }
    return best;
  }
  // The list of the sound that belongs to the picture
  public static string Sound(string m) {
    foreach (string s in m.Replace("\r", "").Split('\n')) {
      var r = Regex.Match(s, "^#EXT-X-MEDIA:TYPE=AUDIO,.*URI=\"([^\"?]+)");
      if (r.Success && Name(r.Groups[1].Value)) return r.Groups[1].Value;
    }
    return null;
  }
  // ---------- one file out of two: the sound becomes the second track ----------
  static void Set(byte[] b, int i, uint v) { for (int k = 0; k < 4; k++) b[i + k] = (byte)(v >> 8 * (3 - k)); }
  static List<byte[]> Boxes(byte[] b, int from) {
    var r = new List<byte[]>();
    for (int i = from; i + 8 <= b.Length; ) {
      long n = U(b, i);
      if (n < 8 || i + n > b.Length) return null;
      var x = new byte[n];
      Array.Copy(b, i, x, 0, (int)n);
      r.Add(x);
      i += (int)n;
    }
    return r;
  }
  static byte[] Pack(string tag, IEnumerable<byte[]> l) {
    var inside = l.SelectMany(x => x).ToArray();
    var r = new byte[inside.Length + 8];
    Set(r, 0, (uint)r.Length);
    Encoding.ASCII.GetBytes(tag).CopyTo(r, 4);
    inside.CopyTo(r, 8);
    return r;
  }
  static List<byte[]> Inside(byte[] file, string tag) {
    var l = file == null ? null : Boxes(file, 0);
    var x = l == null ? null : l.FirstOrDefault(b => Tag(b, 0) == tag);
    return x == null ? null : Boxes(x, 8);
  }
  // Where a "tkhd" box keeps the number of its track
  static int NumberAt(byte[] tkhd) { return tkhd[8] == 1 ? 28 : 20; }
  public static uint TrackOf(byte[] init) {
    var trak = (Inside(init, "moov") ?? new List<byte[]>()).FirstOrDefault(x => Tag(x, 0) == "trak");
    var head = trak == null ? null : (Boxes(trak, 8) ?? new List<byte[]>()).FirstOrDefault(x => Tag(x, 0) == "tkhd");
    return head == null || head.Length < NumberAt(head) + 4 ? 1 : U(head, NumberAt(head));
  }
  // null: the files are not what is expected, then the picture stays alone
  public static byte[] Join(byte[] video, byte[] audio) {
    var top = Boxes(video, 0);
    List<byte[]> v = Inside(video, "moov"), a = Inside(audio, "moov");
    if (top == null || v == null || a == null) return null;
    uint n = TrackOf(video) + 1;
    var trak = a.FirstOrDefault(x => Tag(x, 0) == "trak");
    byte[] mvex = v.FirstOrDefault(x => Tag(x, 0) == "mvex"), more = a.FirstOrDefault(x => Tag(x, 0) == "mvex"),
        mvhd = v.FirstOrDefault(x => Tag(x, 0) == "mvhd");
    if (trak == null || mvex == null || more == null || mvhd == null || v.Count(x => Tag(x, 0) == "trak") != 1) return null;
    var parts = Boxes(trak, 8);
    var ex = Boxes(more, 8);
    var ex0 = Boxes(mvex, 8);
    if (parts == null || ex == null || ex0 == null) return null;
    var head = parts.FirstOrDefault(x => Tag(x, 0) == "tkhd");
    var trex = ex.FirstOrDefault(x => Tag(x, 0) == "trex");
    if (head == null || trex == null || head.Length < NumberAt(head) + 4 || trex.Length < 16) return null;
    Set(head, NumberAt(head), n);
    Set(trex, 12, n);
    Set(mvhd, mvhd.Length - 4, n + 1);
    var moov = new List<byte[]>();
    foreach (var x in v) {
      if (Tag(x, 0) == "mvex") { ex0.Add(trex); moov.Add(Pack("mvex", ex0)); continue; }
      moov.Add(x);
      if (Tag(x, 0) == "trak") moov.Add(Pack("trak", parts));
    }
    return top.SelectMany(x => Tag(x, 0) == "moov" ? Pack("moov", moov) : x).ToArray();
  }
  // Every piece gets the number of its track and its own place in the row. The piece was checked by Shift
  public static void Mark(byte[] b, uint track, ref uint seq) {
    for (int i = 0; i + 8 <= b.Length; i += (int)U(b, i)) {
      if (Tag(b, i) != "moof") continue;
      int e = i + (int)U(b, i);
      for (int j = i + 8; j + 8 <= e; j += (int)U(b, j)) {
        if (Tag(b, j) == "mfhd") Set(b, j + 12, ++seq);
        if (Tag(b, j) != "traf") continue;
        for (int k = j + 8, z = j + (int)U(b, j); k + 8 <= z; k += (int)U(b, k)) if (Tag(b, k) == "tfhd") Set(b, k + 12, track);
      }
    }
  }
  public static List<string> Plan(string m, double seconds, out string head) {
    var r = new List<string>();
    var h = Regex.Match(m, "#EXT-X-MAP:URI=\"([^\"]+)\"");
    head = h.Success ? h.Groups[1].Value : "";
    if (!Name(head) || m.Contains("BYTERANGE") || m.Contains("#EXT-X-KEY")) return r;
    double d = 3, sum = 0;
    foreach (string s in m.Replace("\r", "").Split('\n').Select(x => x.Trim())) {
      var q = Regex.Match(s, @"^#EXTINF:([\d.]+)");
      if (q.Success) {
        if (!double.TryParse(q.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out d) || d <= 0) d = 3; continue;
      }
      if (s == "" || s[0] == '#') continue; if (!Name(s)) { r.Clear(); return r; } if (sum >= seconds) break; r.Add(s); sum += d;
    }
    return r;
  }
  static uint U(byte[] b, int i) { return (uint)b[i] << 24 | (uint)b[i + 1] << 16 | (uint)b[i + 2] << 8 | b[i + 3]; }
  static string Tag(byte[] b, int i) { return Encoding.ASCII.GetString(b, i + 4, 4); }
  // Pieces remember their time inside the full trailer. Moved to zero, otherwise the player waits. Keeps only moof and mdat boxes
  public static byte[] Shift(byte[] b, ref long shift) {
    var o = new MemoryStream(); int i = 0;
    while (i + 8 <= b.Length) {
      long n = U(b, i); if (n < 8 || i + n > b.Length) return null; string t = Tag(b, i);
      if (t == "moof") {
        int e = i + (int)n;
        for (int j = i + 8; j + 8 <= e; ) {
          long z = U(b, j); if (z < 8 || j + z > e) return null;
          if (Tag(b, j) == "traf") for (int k = j + 8; k + 8 <= j + z; ) {
            long y = U(b, k); if (y < 8 || k + y > j + z) return null; string q = Tag(b, k);
            if (q == "tfhd" && (y < 16 || (U(b, k + 8) & 1) != 0)) return null;      // absolute offsets would break after joining
            if (q == "tfdt") {
              if (y < 16) return null;
              bool wide = b[k + 8] == 1;
              if (wide && y < 20) return null;
              long v = wide ? (long)((ulong)U(b, k + 12) << 32 | U(b, k + 16)) : U(b, k + 12);
              if (shift < 0) shift = v;
              v = Math.Max(0, v - shift);
              for (int c = 0, w = wide ? 8 : 4; c < w; c++) b[k + 12 + c] = (byte)(v >> 8 * (w - 1 - c));
            }
            k += (int)y;
          }
          j += (int)z;
        }
      }
      if (t == "moof" || t == "mdat") o.Write(b, i, (int)n); i += (int)n;
    }
    return o.Length == 0 ? null : o.ToArray();
  }
}
}
