// One game installed in two places (Steam and Epic, two folders) is one tile. Its menu says which copy starts.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace YakL {

static class Twins {
  static bool Fits(Game g) { return !g.IsApp && g.Rom == "" && g.Store != "demo"; }
  // The same number on Steam or the same name
  public static List<List<Game>> Groups(List<Game> l) {
    var all = new List<List<Game>>();
    var known = new Dictionary<string, List<Game>>();
    foreach (var g in l.Where(Fits)) {
      string name = Text.Norm(g.Title);
      var keys = new[] { g.AppId == "" ? "" : "#" + g.AppId, name.Length < 2 ? "" : name }.Where(k => k != "").ToList();
      List<Game> mine = null;
      foreach (string k in keys) {
        List<Game> had;
        if (!known.TryGetValue(k, out had) || had == mine) continue;
        if (mine == null) { mine = had; continue; }
        mine.AddRange(had);      // the name leads to one group and the number to another: they are one
        all.Remove(had);
        foreach (string x in known.Where(x => x.Value == had).Select(x => x.Key).ToList()) known[x] = mine;
      }
      if (mine == null) { mine = new List<Game>(); all.Add(mine); }
      mine.Add(g);
      foreach (string k in keys) known[k] = mine;
    }
    return all.Where(x => x.Count > 1).ToList();
  }
  // The copy the player has chosen, otherwise the one played last
  public static Game First(List<Game> l) {
    return l.FirstOrDefault(g => g.Main) ?? l.OrderByDescending(g => Math.Max(g.Last, g.StoreLast)).First();
  }
  public static List<Game> Fold(List<Game> l) {
    var groups = Settings.Bool("twins") ? Groups(l) : new List<List<Game>>();
    var under = new HashSet<Game>();
    var top = new Dictionary<Game, List<Game>>();
    foreach (var x in groups) {
      var f = First(x);
      top[f] = x;
      foreach (var g in x) if (g != f) under.Add(g);
    }
    foreach (var g in l) { List<Game> x; g.Copies = top.TryGetValue(g, out x) ? x : null; }
    return under.Count == 0 ? l : l.Where(g => !under.Contains(g)).ToList();
  }
  static string Place(Game g) {
    string at = g.Dir != "" ? g.Dir : g.Program;
    return Stores.NameOf(g.Store) + (at == "" ? "" : "   ·   " + at);
  }
  public static Entry Row(Win w, Game g) {
    var l = g.Copies;
    if (l == null) return null;
    return new Entry {
      Icon = "\uE8C8", Text = L.T("twin.title"), Value = () => Stores.NameOf(g.Store),
      Do = () => w.Show(Popup.Menu(L.T("twin.title"), l.Select(x => new Entry {
        Text = Place(x), Check = () => x == g, Do = () => Choose(w, l, x)
      })))
    };
  }
  public static void Choose(Win w, List<Game> l, Game one) {
    bool fav = l.Any(x => x.Fav);
    var tags = l.SelectMany(x => x.Tags).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
    foreach (var x in l) {
      x.Main = x == one;
      if (x == one) { x.Fav = fav; x.Tags = tags; }
      Library.Keep(x, x == l[l.Count - 1]);
    }
    if (w == null) return;
    Library.Games();
    if (w.TopScreen is GamePage) { w.Back_(); w.OpenGame(one); }
    w.Toast(L.T("done"));
  }
}
}
