// What Steam sells for a game besides the game itself, with today's prices.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace YakL {

class Addon { public string Id = "", Name = "", Picture = ""; public long Date; }

static class Addons {
  static string FileOf(string id) { return "dlc_" + id + "_" + L.Steam + ".json"; }
  // "Crusader Kings III: Royal Court" in the list of Crusader Kings III is just "Royal Court"
  public static string Short(string game, string name) {
    Func<string, string> bare = s => Regex.Replace(s ?? "", "[™®©]", "").Trim();
    string n = bare(name);
    var w = Regex.Matches(bare(game), @"[\p{L}\p{Nd}]+").Cast<Match>().Select(x => Regex.Escape(x.Value)).ToArray();
    if (w.Length == 0) return n;
    var m = Regex.Match(n, "^" + string.Join(@"[^\p{L}\p{Nd}]*", w) + @"[\s:\-–—]+(?=\S)", Rx.Any);
    return m.Success ? n.Substring(m.Length) : n;
  }
  public static List<Addon> Parse(string json) {
    var r = new List<Addon>();
    try {
      object o = J.Parse(json);
      string game = J.Str(o, "name");
      foreach (var x in J.List(o, "dlc")) {
        string id = J.Str(x, "id"), pic = J.Str(x, "header_image");
        if (!Regex.IsMatch(id, @"^\d{1,10}$") || J.Str(x, "name").Trim() == "" || r.Any(y => y.Id == id)) continue;
        r.Add(new Addon {
          Id = id, Name = Short(game, J.Str(x, "name")), Picture = Online.Steamy(pic) ? pic : "", Date = J.Num(x, "release_date", "steam")
        });
      }
    } catch (Exception e) { Log.Error("addons", e); }
    return r;
  }
  public static List<Addon> Of(Game g) {
    string id = Online.AppId(g);
    string s = id == "" ? null : Net.Cached("https://store.steampowered.com/api/dlcforapp/?appid=" + id + "&l=" + L.Steam, FileOf(id), 1);
    return s == null ? new List<Addon>() : Parse(s);
  }
  public static int PeekCount(Game g) {
    string s = g.AppId == "" ? null : Net.Had(FileOf(g.AppId));
    return s == null ? 0 : Parse(s).Count;
  }
  // Steam writes what is downloaded into the file of the game
  public static HashSet<string> Have(string manifest) {
    return new HashSet<string>(Regex.Matches(manifest ?? "", "\"dlcappid\"\\s+\"(\\d+)\"").Cast<Match>().Select(m => m.Groups[1].Value));
  }
  static HashSet<string> Have(Game g) {
    try {
      string f = g.Store == "steam" && g.Dir != "" ? Path.GetFullPath(Path.Combine(g.Dir, @"..\..\appmanifest_" + g.SteamId + ".acf")) : "";
      if (f != "" && File.Exists(f)) return Have(File.ReadAllText(f));
    } catch (Exception e) { Log.Error("addons here", e); }
    return new HashSet<string>();
  }
  // Discounts first, then the new ones, what is installed last
  public static List<Addon> Sort(IEnumerable<Addon> l, HashSet<string> have, Func<Addon, int> off) {
    return l.OrderBy(x => have.Contains(x.Id)).ThenByDescending(off).ThenByDescending(x => x.Date).ToList();
  }
  public static ListPage Page(Win w, Game g) {
    return new ListPage(w, L.T("dlc.title"), L.T("dlc.none"), 0, () => {
      var all = Of(g);
      var have = Have(g);
      var prices = Wishes.Ask(all.Select(x => new Wish { Id = x.Id, Name = x.Name }).ToList());
      Func<Addon, Price> of = x => { Price p; return prices.TryGetValue(x.Id, out p) ? p : new Price(); };
      int sale = all.Count(x => of(x).Off > 0 && !have.Contains(x.Id));
      return new Sheet {
        Under = g.Title + (sale > 0 ? "   ·   " + L.T("dlc.sale", sale) : ""),
        Lines = Sort(all, have, x => of(x).Off).Select(x => {
          var p = of(x);
          bool here = have.Contains(x.Id);
          return new Line {
            Pic = x.Picture, Icon = "\uE74C", Title = x.Name, Side = here ? L.T("dlc.here") : p.Now, Dim = here,
            Note = !here && p.Off > 0 ? L.T("wish.sale", p.Off, p.Was) : x.Date > 0 ? L.Date(Library.FromUnix(x.Date), true) : "",
            Do = () => {
              if (SteamStore.Root != "") Runner.Store("steam://store/" + x.Id);
              else Runner.Web("https://store.steampowered.com/app/" + x.Id);
            }
          };
        }).ToList()
      };
    });
  }
}
}
