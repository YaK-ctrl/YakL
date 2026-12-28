// Games to buy later, with today's price on Steam.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace YakL {

class Wish { public string Id = "", Name = "", Picture = ""; }
class Price { public int Off; public string Now = "", Was = ""; }

static class Wishes {
  static readonly object gate = new object();
  static string FilePath { get { return Paths.In("wishes.json"); } }
  public static List<Wish> All {
    get {
      lock (gate) return J.List(J.Load(FilePath)).Select(x => new Wish {
        Id = J.Str(x, "id"), Name = J.Str(x, "name"), Picture = Online.Steamy(J.Str(x, "picture")) ? J.Str(x, "picture") : ""
      }).Where(x => Regex.IsMatch(x.Id, @"^\d{1,10}$") && x.Name != "").ToList();
    }
  }
  static void Save(IEnumerable<Wish> l) {
    J.Save(FilePath, l.Select(x => (object)new Dictionary<string, object> {
      { "id", x.Id }, { "name", x.Name }, { "picture", x.Picture }
    }).ToArray());
  }
  public static bool Add(Wish w) {
    lock (gate) { var l = All; if (l.Any(x => x.Id == w.Id)) return false; l.Add(w); Save(l); return true; }
  }
  public static void Remove(string id) { lock (gate) Save(All.Where(x => x.Id != id)); }

  // ---------- Steam ----------
  public static List<Wish> Found(string json) {
    return J.List(J.Parse(json), "items").Where(x => J.Str(x, "type") == "app").Take(8).Select(x => new Wish {
      Id = J.Str(x, "id"), Name = J.Str(x, "name"), Picture = J.Str(x, "tiny_image")
    }).Where(x => x.Id != "" && x.Name != "").ToList();
  }
  // The number of the Steam account that was used last on this PC
  public static string Account(string root) {
    string f = Path.Combine(root, @"config\loginusers.vdf");
    if (root == "" || !File.Exists(f)) return "";
    var users = J.Get(Vdf.Parse(File.ReadAllText(f)), "users") as Dictionary<string, object>;
    if (users == null) return "";
    var ids = users.Where(x => Regex.IsMatch(x.Key, @"^7656\d{13}$")).ToList();
    return ids.Where(x => J.Str(x.Value, "MostRecent") == "1").Concat(ids).Select(x => x.Key).FirstOrDefault() ?? "";
  }
  // The list in Steam: numbers of games, the most wanted first. A hidden profile gives an empty answer
  public static List<string> Ids(string json) {
    return J.List(J.Parse(json), "response", "items").OrderBy(x => J.Num(x, "priority") == 0 ? long.MaxValue : J.Num(x, "priority"))
        .Select(x => J.Str(x, "appid")).Where(x => Regex.IsMatch(x, @"^\d{1,10}$")).Take(300).ToList();
  }
  public static List<Wish> Named(string json) {
    return J.List(J.Parse(json), "response", "store_items").Select(x => {
      string form = J.Str(x, "assets", "asset_url_format"), file = J.Str(x, "assets", "small_capsule");
      string pic = form == "" || file == "" ? "" : Online.Cdn + form.Replace("${FILENAME}", file);
      return new Wish { Id = J.Str(x, "appid"), Name = J.Str(x, "name").Trim(), Picture = Online.Steamy(pic) ? pic : "" };
    }).Where(x => x.Id != "" && x.Name != "").ToList();
  }
  // How many games were added
  public static int AddAll(IEnumerable<Wish> l) {
    lock (gate) {
      var all = All;
      var fresh = l.Where(x => all.All(y => y.Id != x.Id)).ToList();
      if (fresh.Count > 0) Save(all.Concat(fresh));
      return fresh.Count;
    }
  }
  static void Import(Win w) {
    if (!Net.Allowed) { w.Toast(L.T("wish.offline")); return; }
    w.Toast(L.T("list.wait"));
    Work.Run("wish import", () => {
      int added = -1;
      try {
        string me = Account(SteamStore.Root);
        var ids = me == "" ? new List<string>()
            : Ids(Net.Get("https://api.steampowered.com/IWishlistService/GetWishlist/v1?steamid=" + me));
        for (int k = 0; k < ids.Count; k += 50) {
          string q = "{\"ids\":[" + string.Join(",", ids.Skip(k).Take(50).Select(x => "{\"appid\":" + x + "}"))
              + "],\"context\":{\"language\":\"english\",\"country_code\":\"US\"},\"data_request\":{\"include_assets\":true}}";
          var part = Named(Net.Get("https://api.steampowered.com/IStoreBrowseService/GetItems/v1?input_json=" + Uri.EscapeDataString(q)));
          added = Math.Max(added, 0) + AddAll(ids.Select(x => part.FirstOrDefault(y => y.Id == x)).Where(x => x != null));
        }
      } catch (Exception e) { Log.Error("wish import", e); }
      w.Later(() => {
        if (added > 0) Again(w);
        w.Toast(added < 0 ? L.T("wish.closed") : L.T("wish.imported", added));
      });
    });
  }
  // A game without a price (free, or not out yet) is not in the answer
  public static Dictionary<string, Price> Prices(string json) {
    var r = new Dictionary<string, Price>();
    var all = J.Parse(json) as Dictionary<string, object>;
    if (all != null) foreach (var x in all) {
      object p = J.Get(x.Value, "data", "price_overview");
      if (p == null) continue;
      r[x.Key] = new Price {
        Off = (int)J.Num(p, "discount_percent"), Now = J.Str(p, "final_formatted"), Was = J.Str(p, "initial_formatted")
      };
    }
    return r;
  }
  public static Dictionary<string, Price> Ask(List<Wish> l) {
    var r = new Dictionary<string, Price>();
    for (int k = 0; k < l.Count; k += 50) {
      string ids = string.Join(",", l.Skip(k).Take(50).Select(x => x.Id).OrderBy(x => x));
      string url = "https://store.steampowered.com/api/appdetails?filters=price_overview&appids=" + ids;
      string s = Net.Cached(url, "prices_" + Text.Hash(ids).ToString("x8") + ".json", .25);
      if (s != null) try { foreach (var x in Prices(s)) r[x.Key] = x.Value; } catch (Exception e) { Log.Error("prices", e); }
    }
    return r;
  }

  public static ListPage Page(Win w) {
    return new ListPage(w, L.T("wish.title"), "", 0, () => {
      var all = All;
      var prices = Ask(all);
      Func<Wish, Price> of = x => { Price p; return prices.TryGetValue(x.Id, out p) ? p : new Price(); };
      var r = new Sheet { Under = L.T("wish.text") };
      r.Lines.Add(new Line { Icon = "\uE710", Title = L.T("wish.add"), Note = L.T("wish.add.help"), Do = () => Search(w) });
      if (Stores.On("steam") && SteamStore.Root != "")
        r.Lines.Add(new Line { Icon = "\uE896", Title = L.T("wish.import"), Note = L.T("wish.import.help"), Do = () => Import(w) });
      foreach (var x in all.OrderByDescending(x => of(x).Off).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)) {
        var one = x;
        var p = of(one);
        r.Lines.Add(new Line {
          Pic = one.Picture, Icon = "\uE734", Title = one.Name,
          Note = p.Off > 0 ? L.T("wish.sale", p.Off, p.Was) : "", Side = p.Now, Do = () => Menu(w, one)
        });
      }
      return r;
    });
  }
  static void Menu(Win w, Wish x) {
    w.Show(Popup.Menu(x.Name, new[] {
      new Entry {
        Icon = "\uE774", Text = L.T("game.steam"), Do = () => Runner.Web("https://store.steampowered.com/app/" + x.Id)
      },
      new Entry {
        Icon = "\uE74D", Text = L.T("remove"), Do = () => {
          Remove(x.Id);
          Again(w);
          w.Toast(L.T("wish.removed", x.Name), L.T("undo"), () => { Add(x); Again(w); });
        }
      }
    }));
  }
  static void Again(Win w) { if (w.TopScreen is ListPage) w.Open(Page(w)); }
  static void Search(Win w) {
    w.Show(Popup.Input(L.T("wish.add"), "", name => {
      if (name.Trim() == "") return;
      if (!Net.Allowed) { w.Toast(L.T("wish.offline")); return; }
      w.Toast(L.T("list.wait"));
      Work.Run("wish search", () => {
        string url = "https://store.steampowered.com/api/storesearch/?l=english&cc=US&term=" + Uri.EscapeDataString(name.Trim());
        var l = new List<Wish>();
        try { l = Found(Net.Get(url)); } catch (Exception e) { Log.Error("wish search", e); }
        w.Later(() => {
          if (!(w.TopScreen is ListPage) || w.Pop != null) return;
          if (l.Count == 0) { w.Toast(L.T("wish.none")); return; }
          w.Show(Popup.Menu(L.T("wish.which"), l.Select(x => new Entry {
            Text = x.Name, Do = () => { bool ok = Add(x); Again(w); w.Toast(L.T(ok ? "wish.added" : "wish.have", x.Name)); }
          })));
        });
      });
    }));
  }
}
}
