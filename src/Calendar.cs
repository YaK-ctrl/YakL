// When the games from the wish list come out. Steam tells how exact a date is: a day, a month, a quarter or only a year.
using System;
using System.Collections.Generic;
using System.Linq;

namespace YakL {

class Coming { public string Id = "", Name = "", Pic = "", Kind = ""; public DateTime At; public bool Soon; }

static class Releases {
  public static List<Coming> Parse(string json) {
    var r = new List<Coming>();
    foreach (object x in J.List(J.Parse(json), "response", "store_items")) {
      object d = J.Get(x, "release");
      long at = J.Num(d, "steam_release_date");
      string kind = J.Str(d, "coming_soon_display");
      var c = new Coming {
        Id = J.Str(x, "appid"), Name = J.Str(x, "name").Trim(), Soon = J.Bool(d, "is_coming_soon"),
        Kind = at <= 0 ? "" : kind.StartsWith("date_") ? kind.Substring(5) : kind == "" ? "full" : "",
        At = at <= 0 ? DateTime.MaxValue : Library.FromUnix(at)
      };
      // "In 2027" is kept by Steam as the last day of the year in another part of the world: a day there may be the next one here
      if (c.Kind != "" && c.Kind != "full") c.At = new DateTime(1970, 1, 1).AddSeconds(at).Date;
      if (c.Id != "" && c.Name != "") r.Add(c);
    }
    return r;
  }
  public static string Date(Coming c) {
    if (c.Kind == "full") return L.Date(c.At, c.At.Year != DateTime.Today.Year);
    if (c.Kind == "month") { string s = c.At.ToString("MMMM yyyy", L.Culture); return char.ToUpper(s[0], L.Culture) + s.Substring(1); }
    if (c.Kind == "quarter") return L.T("cal.quarter", (c.At.Month + 2) / 3, c.At.Year);
    return c.Kind == "year" ? c.At.Year.ToString() : L.T("cal.unknown");
  }
  public static string Left(Coming c, DateTime today) {
    if (!c.Soon) return L.T("cal.out");
    if (c.Kind != "full") return "";
    int n = (c.At.Date - today.Date).Days;
    return n <= 0 ? L.T("cal.today") : n == 1 ? L.T("cal.tomorrow") : L.T("cal.days", n);
  }
  // The nearest first. A year without a month stands after everything exact in it. What came out lately stands at the end
  public static List<Coming> Sort(IEnumerable<Coming> l, DateTime today) {
    var all = l.Where(c => c.Soon || c.At <= today.AddDays(1) && c.At > today.AddDays(-45)).ToList();
    Func<Coming, int> rough = c => c.Kind == "full" ? 0 : c.Kind == "month" ? 1 : c.Kind == "quarter" ? 2 : 3;
    return all.Where(c => c.Soon).OrderBy(c => c.Kind == "" ? DateTime.MaxValue : c.At.Date).ThenBy(rough).ThenBy(c => c.Name)
        .Concat(all.Where(c => !c.Soon).OrderByDescending(c => c.At)).ToList();
  }
  static List<Coming> Ask(List<Wish> l) {
    var r = new List<Coming>();
    for (int k = 0; k < l.Count; k += 50) {
      var part = l.Skip(k).Take(50).ToList();
      string ids = string.Join(",", part.Select(x => x.Id).OrderBy(x => x));
      string q = "{\"ids\":[" + string.Join(",", ids.Split(',').Select(x => "{\"appid\":" + x + "}"))
          + "],\"context\":{\"language\":\"english\",\"country_code\":\"US\"},\"data_request\":{\"include_release\":true}}";
      string s = Net.Cached("https://api.steampowered.com/IStoreBrowseService/GetItems/v1?input_json=" + Uri.EscapeDataString(q),
          "release_" + Text.Hash(ids).ToString("x8") + ".json", .5);
      if (s == null) continue;
      try {
        foreach (var c in Parse(s)) {
          var w = part.FirstOrDefault(x => x.Id == c.Id);
          if (w == null) continue;
          c.Name = w.Name;
          c.Pic = w.Picture;
          r.Add(c);
        }
      } catch (Exception e) { Log.Error("release dates", e); }
    }
    return r;
  }
  public static bool On { get { return Settings.Bool("calendar") && Settings.Bool("wishes"); } }
  public static ListPage Page(Win w) {
    return new ListPage(w, L.T("cal.title"), L.T("cal.none"), 0, () => {
      var today = DateTime.Today;
      return new Sheet {
        Under = L.T("cal.text"), Lines = Sort(Ask(Wishes.All), today).Select(c => new Line {
          Pic = c.Pic, Icon = "\uE787", Title = c.Name, Note = Left(c, today), Side = Date(c), Dim = !c.Soon,
          Do = () => Runner.Web("https://store.steampowered.com/app/" + c.Id)
        }).ToList()
      };
    });
  }
}
}
