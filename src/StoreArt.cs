// Pictures and a few words from the store of a game. Asked only for what Steam does not have.
// Epic, itch.io and Heroic keep the addresses in their own files on this PC, GOG and Microsoft have open pages.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace YakL {

class StoreInfo {
  public List<string> Covers = new List<string>(), Wide = new List<string>();      // the best one first
  public Facts Facts = new Facts();
}

static class StoreArt {
  static readonly object gate = new object();
  static readonly Regex Known_ = new Regex(@"^https://([a-z0-9-]+\.)*(epicgames\.com|unrealengine\.com|gog-statics\.com|gog\.com"
      + @"|s-microsoft\.com|itch\.zone|media-amazon\.com|ssl-images-amazon\.com|steamgriddb\.com)/[\w./%~,+=&?()-]+$",
      Rx.Any);
  public static bool Good(string url) { return url != null && !url.Contains("..") && Known_.IsMatch(url); }
  // The same screenshot in a smaller size
  public static string Small(string url) {
    return url.Replace("?w=1920&", "?w=640&").Replace("_1600.jpg", "_product_card_screenshot_748.jpg");
  }
  static List<string> Only(params string[] l) { return l.Where(Good).Distinct().ToList(); }
  static string Sized(string url, string size) { return url == "" || url.Contains("?") ? url : url + "?" + size; }
  static string Part(string s, string rule) { return Regex.Match(s ?? "", rule).Groups[1].Value; }
  static string Day(string s) {
    DateTime d;
    return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out d) && d.Year > 1975
        && d.Year < 2100 ? L.Date(d, true) : "";
  }
  // Two or three sentences are enough
  public static string Short(string s, int max = 330) {
    s = Regex.Replace(s ?? "", @"\s+", " ").Trim();
    if (s.Length <= max) return s;
    int at = s.LastIndexOfAny(new[] { '.', '!', '?' }, max - 1);
    if (at > max / 3) return s.Substring(0, at + 1);
    at = s.LastIndexOf(' ', max - 1);
    return s.Substring(0, at > 0 ? at : max).TrimEnd(',', ';', ':', '-') + "…";
  }

  public static StoreInfo Of(Game g) {
    if (g.IsApp || g.Rom != "") return null;
    string id = g.Id.Substring(g.Id.IndexOf(':') + 1);
    try {
      if (g.Store == "epic") return Epic(Part(g.Uri, "%3A([0-9a-f]{32})%3A"));
      if (g.Store == "gog" && Regex.IsMatch(id, @"^\d{1,12}$")) return Gog(id);
      if (g.Store == "xbox") return Xbox(Part(g.Uri, @"^shell:AppsFolder\\([\w.-]+)!"));
      if (g.Store == "itch" && Regex.IsMatch(id, @"^\d{1,12}$")) return Itch(id);
      if (g.Store == "amazon") return Amazon(id);
      if (g.Store == "heroic" && id.Contains(":")) return Heroic(id.Split(':')[0], id.Substring(id.IndexOf(':') + 1));
    } catch (Exception e) { Log.Error("store page of " + g.Id, e); }
    return null;
  }

  // ---------- Epic: the catalogue that its launcher keeps for itself, JSON written as base64 ----------
  static string stamp = "";
  static Dictionary<string, StoreInfo> epic = new Dictionary<string, StoreInfo>();
  static StoreInfo Epic(string item) {
    var f = new FileInfo(Path.Combine(Known.ProgramData, @"Epic\EpicGamesLauncher\Data\Catalog\catcache.bin"));
    if (item == "") return null;
    if (!f.Exists) return EpicMore.Info(item);
    lock (gate) {
      string now = f.LastWriteTimeUtc.Ticks + "|" + f.Length;
      if (now != stamp) {
        stamp = now;
        epic = new Dictionary<string, StoreInfo>();
        using (var s = new StreamReader(new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
          epic = Catalog(s.ReadToEnd());
      }
      StoreInfo r;
      return epic.TryGetValue(item, out r) ? r : EpicMore.Info(item);
    }
  }
  public static Dictionary<string, StoreInfo> Catalog(string text) {
    var r = new Dictionary<string, StoreInfo>();
    foreach (object x in J.List(J.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(text.Trim())))))
      if (J.Str(x, "id") != "") r[J.Str(x, "id")] = One(x);
    return r;
  }
  // One game in the catalogue of Epic
  public static StoreInfo One(object x) {
    var pics = J.List(x, "keyImages").ToList();
    Func<string, string, string> pic = (kind, size) =>
        Sized(pics.Where(p => J.Str(p, "type") == kind).Select(p => J.Str(p, "url")).FirstOrDefault() ?? "", size);
    const string tall = "h=900&resize=1&w=675", wide = "h=1080&resize=1&w=1920";
    var s = new StoreInfo {
      Covers = Only(pic("DieselGameBoxTall", tall), pic("OfferImageTall", tall)),
      Wide = Only(pic("DieselGameBox", wide), pic("OfferImageWide", wide), pic("DieselStoreFrontWide", wide))
    };
    s.Facts.Developer = J.Str(x, "developer").Trim();
    s.Facts.About = Words(J.Str(x, "description"), J.Str(x, "title"));
    return s;
  }
  // Many games have only their own name instead of a description
  static string Words(string s, string title) {
    s = Text.Plain(s);
    return Text.Norm(s) == Text.Norm(title) || s.Length < 25 ? "" : Short(s);
  }

  // ---------- GOG ----------
  static StoreInfo Gog(string id) {
    string s = Net.Cached("https://api.gog.com/v2/games/" + id + "?locale=" + Uri.EscapeDataString(Place), "gog_" + id + "_" + L.Code
        + ".json", 30);
    return s == null ? null : GogPage(s);
  }
  static string Place { get { try { return CultureInfo.CreateSpecificCulture(L.Code).Name; } catch { return "en-US"; } } }
  public static StoreInfo GogPage(string json) {
    object x = J.Parse(json), more = J.Get(x, "_embedded");
    string box = J.Str(x, "_links", "boxArtImage", "href");
    var r = new StoreInfo {
      Covers = Only(Regex.Replace(box, @"^(.+/[0-9a-f]{64})\.jpg$", "$1_glx_vertical_cover.jpg"), box),
      Wide = Only(J.Str(x, "_links", "galaxyBackgroundImage", "href"), J.Str(x, "_links", "backgroundImage", "href"))
    };
    // Its descriptions begin with advertising too often, so there are none
    r.Facts.Developer = string.Join(", ", J.List(more, "developers").Select(d => J.Str(d, "name")).Where(d => d != ""));
    r.Facts.Genres = string.Join(", ", J.List(more, "tags").Take(3).Select(t => J.Str(t, "name")).Where(t => t != ""));
    r.Facts.Released = Day(J.Str(more, "product", "globalReleaseDate"));
    r.Facts.Shots = J.List(more, "screenshots").Take(10).Select(p => J.Str(p, "_links", "self", "href")
        .Replace("{formatter}", "1600")).Where(Good).ToList();
    return r;
  }

  // ---------- Xbox and Microsoft Store ----------
  static StoreInfo Xbox(string family) {
    if (family == "") return null;
    string s = Net.Cached("https://displaycatalog.mp.microsoft.com/v7.0/products/lookup?alternateId=PackageFamilyName&value="
        + Uri.EscapeDataString(family) + "&market=US&languages=" + Uri.EscapeDataString(Place) + ",en-us&fieldsTemplate=Details",
        "xbox_" + family + "_" + L.Code + ".json", 30);
    return s == null ? null : XboxPage(s);
  }
  public static StoreInfo XboxPage(string json) {
    object p = J.List(J.Parse(json), "Products").FirstOrDefault(), x = J.List(p, "LocalizedProperties").FirstOrDefault();
    if (x == null) return null;
    var pics = J.List(x, "Images").ToList();
    Func<string, string, IEnumerable<string>> pic = (kind, size) => pics.Where(i => J.Str(i, "ImagePurpose") == kind)
        .Select(i => J.Str(i, "Uri")).Where(u => u != "").Select(u => Sized(u.StartsWith("//") ? "https:" + u : u, size));
    const string tall = "h=900&format=jpg", wide = "w=1920&format=jpg";
    var r = new StoreInfo {
      Covers = Only(pic("Poster", tall).Concat(pic("BoxArt", tall)).ToArray()),
      Wide = Only(pic("SuperHeroArt", wide).Concat(pic("TitledHeroArt", wide)).ToArray())
    };
    string few = J.Str(x, "ShortDescription"), dev = J.Str(x, "DeveloperName");
    r.Facts.About = Words(few.Trim().Length > 40 ? few : J.Str(x, "ProductDescription"), J.Str(x, "ProductTitle"));
    r.Facts.Developer = (dev == "" ? J.Str(x, "PublisherName") : dev).Trim();
    r.Facts.Released = Day(J.Str(J.List(p, "MarketProperties").FirstOrDefault(), "OriginalReleaseDate"));
    r.Facts.Shots = pic("Screenshot", wide).Where(Good).Distinct().Take(10).ToList();
    return r;
  }

  // ---------- itch.io, Amazon Games: their databases ----------
  static StoreInfo Itch(string id) {
    var x = Lite.Rows(Path.Combine(Known.AppData, @"itch\db\butler.db"), "SELECT * FROM games WHERE id = " + id, 60).FirstOrDefault();
    if (x == null) return null;
    // a moving cover has a still copy
    var r = new StoreInfo { Covers = Only(Lite.Of(x, "still_cover_url"), Lite.Of(x, "cover_url")) };
    r.Facts.About = Words(Lite.Of(x, "short_text"), Lite.Of(x, "title"));
    return r;
  }
  static StoreInfo Amazon(string id) {
    string f = Path.Combine(Known.Local, @"Amazon Games\Data\Games\Sql\GameProductInfo.sqlite");
    if (!File.Exists(f)) return null;
    var x = Lite.Rows(f, "SELECT * FROM DbSet", 60).FirstOrDefault(y => Lite.Of(y, "ProductIdStr") == id);
    return x == null ? null : new StoreInfo { Covers = Only(Lite.Of(x, "ProductIconUrl")) };
  }

  // ---------- Heroic: what it has already asked from the stores ----------
  static StoreInfo Heroic(string shop, string id) {
    string file = shop == "sideload" ? @"sideload_apps\library.json" : @"store_cache\" + shop + "_library.json";
    object all = J.Load(Path.Combine(Known.AppData, "heroic", file));
    object x = J.List(all, "library").Concat(J.List(all, "games")).FirstOrDefault(y => J.Str(y, "app_name") == id);
    if (x == null) return null;
    // "art_cover" is the wide one there, "art_square" stands upright
    var r = new StoreInfo {
      Covers = Only(J.Str(x, "art_square"), J.Str(x, "art_cover")), Wide = Only(J.Str(x, "art_background"), J.Str(x, "art_cover"))
    };
    r.Facts.Developer = J.Str(x, "developer").Trim();
    r.Facts.About = Words(J.Str(x, "extra", "about", "description"), J.Str(x, "title"));
    return r;
  }

  // ---------- on disk ----------
  static string At(Game g, string kind) { return Path.Combine(Paths.Cache, "art", "own_" + Paths.Safe(g.Id) + "_" + kind + ".jpg"); }
  public static string Local(Game g, string kind) {
    if (kind == "logo" || g.Store == "steam" || g.Store == "demo") return null;
    string f = At(g, kind);
    return File.Exists(f) ? f : null;
  }
  public static bool Fetch(Game g) {
    var need = new[] { "cover", "hero" }.Where(k => Online.Local(g, k) == null && !Tried(At(g, k) + ".none")).ToList();
    if (need.Count == 0 || !Net.Allowed) return false;
    var s = Of(g);
    if (s == null) return false;
    bool any = false;
    foreach (string k in need) if (Take(k == "cover" ? s.Covers : s.Wide, At(g, k))) any = true;
    return any;
  }
  static bool Tried(string none) { return File.Exists(none) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(none)).TotalDays < 7; }
  static bool Take(List<string> urls, string f) {
    Directory.CreateDirectory(Path.GetDirectoryName(f));
    foreach (string u in urls) try {
      byte[] b = Net.Bytes(u);
      if (Pictures.Good(b)) return Net.Keep(f, b);
    }
    catch (WebException e) { if (e.Response == null) return false; }      // no connection: asked again later
    try { File.WriteAllText(f + ".none", ""); } catch { }
    return false;
  }
}
}
