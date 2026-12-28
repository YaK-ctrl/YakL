// How much was played: minutes of every day are written to played.json on this PC and go nowhere else.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace YakL {

static class Played {
  const int Keep = 400;      // days
  static readonly object gate = new object();
  static Dictionary<string, Dictionary<string, long>> days;      // "2026-01-31" -> game -> seconds
  static string FilePath { get { return Paths.In("played.json"); } }
  static string Key(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

  static void Read() {
    if (days != null) return;
    days = new Dictionary<string, Dictionary<string, long>>();
    var all = J.Load(FilePath) as Dictionary<string, object>;
    if (all == null) return;
    foreach (var d in all) {
      var one = d.Value as Dictionary<string, object>;
      if (one != null) days[d.Key] = one.Keys.ToDictionary(k => k, k => J.Num(one, k));
    }
  }
  public static void Forget() { lock (gate) days = null; }
  // A night at the game belongs to both days
  public static void Add(string id, DateTime from, DateTime to) {
    if (to <= from || (to - from).TotalDays > 2) return;
    lock (gate) {
      Read();
      while (from < to) {
        DateTime end = from.Date.AddDays(1) < to ? from.Date.AddDays(1) : to;
        Dictionary<string, long> d;
        if (!days.TryGetValue(Key(from), out d)) days[Key(from)] = d = new Dictionary<string, long>();
        long was;
        d.TryGetValue(id, out was);
        d[id] = was + (long)Math.Round((end - from).TotalSeconds);
        from = end;
      }
      string old = Key(to.AddDays(-Keep));
      foreach (string k in days.Keys.Where(k => string.CompareOrdinal(k, old) < 0).ToList()) days.Remove(k);
      try { J.Save(FilePath, days); } catch (Exception e) { Log.Error("played", e); }
    }
  }
  // Seconds of every game for the last n days, today included
  public static Dictionary<string, long> Last(int n, DateTime today) {
    var r = new Dictionary<string, long>();
    lock (gate) {
      Read();
      for (int k = 0; k < n; k++) {
        Dictionary<string, long> d;
        if (!days.TryGetValue(Key(today.AddDays(-k)), out d)) continue;
        foreach (var x in d) { long was; r.TryGetValue(x.Key, out was); r[x.Key] = was + x.Value; }
      }
    }
    return r;
  }
  static string Say(long sec) { return sec < 60 ? "0" : L.Hours(sec); }

  public static ListPage Page(Win w) {
    return new ListPage(w, L.T("played.title"), L.T("played.none"), 0, () => {
      var now = DateTime.Now;
      var month = Last(30, now);
      var games = Library.Games("time").Where(g => g.Played >= 60).ToList();
      var r = new Sheet();
      if (games.Count == 0) return r;
      r.Under = L.T("played.under", Say(Last(1, now).Values.Sum()), Say(Last(7, now).Values.Sum()), Say(month.Values.Sum()),
          Say(games.Sum(g => g.Played)));
      foreach (var x in games) {
        var g = x;
        long m;
        month.TryGetValue(g.Id, out m);
        r.Lines.Add(new Line {
          Game = g, Title = g.Title, Side = L.Hours(g.Played), Part = (double)g.Played / games[0].Played,
          Note = m >= 60 ? L.T("played.month", L.Hours(m)) : L.Ago(g.LastTime), Do = () => w.OpenGame(g)
        });
      }
      return r;
    });
  }
}
}
