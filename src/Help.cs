// Frequent questions, and a check of what is wrong. The check only looks: nothing is changed by itself.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;

namespace YakL {

static class Help {
  // A question and the page of the settings where the answer lives
  static readonly string[,] Questions = {
    { "games", "library", "\uE8F1" }, { "pad", "pad", "\uE7FC" }, { "xbox", "pad", "\uE7FC" }, { "slow", "speed", "\uE945" },
    { "back", "general", "\uE72B" }, { "art", "library", "\uE8B9" }, { "sound", "sound", "\uE7F5" }, { "move", "about", "\uE8DE" }
  };
  public static void Settle(Win w, string page) { w.Push(new Setup(w, Array.IndexOf(Setup.Pages, page), 0)); }
  public static ListPage Page(Win w) {
    return new ListPage(w, L.T("help.title"), "", 0, () => {
      var s = new Sheet();
      s.Lines.Add(new Line {
        Icon = "\uE9D9", Title = L.T("check.title"), Note = L.T("check.title.help"), Do = () => w.Open(Check.Page(w))
      });
      for (int k = 0; k < Questions.GetLength(0); k++) {
        string id = "help." + Questions[k, 0], page = Questions[k, 1];
        s.Lines.Add(new Line { Icon = Questions[k, 2], Title = L.T(id), Do = () => {
          var p = Popup.Menu(L.T(id), new[] {
            new Entry { Icon = "\uE713", Text = L.T("help.go"), Do = () => Settle(w, page) },
            new Entry { Icon = "\uE711", Text = L.T("close"), Do = () => { } }
          });
          p.Text = L.T(id + ".a", AppInfo.Name);
          w.Show(p);
        } });
      }
      return s;
    });
  }
}

static class Check {
  const long Little = 10L << 30;
  const string Fine = "\uE73E", Bad = "\uE7BA";
  public static ListPage Page(Win w) {
    int level = RenderCapability.Tier >> 16;      // may be asked only on the thread of the window
    return new ListPage(w, L.T("check.title"), "", 0, () => Make(w, level));
  }
  // Slow because of the internet. What needs attention comes first
  public static Sheet Make(Win w, int level) {
    var l = new List<Line>();
    Action<Action> part = a => { try { a(); } catch (Exception e) { Log.Error("check", e); } };
    Action<bool, string, string, Action> say = (good, title, note, act) =>
      l.Add(new Line { Icon = good ? Fine : Bad, Title = title, Note = note, Dim = good, Do = good ? null : act });
    part(() => { if (Settings.Safe) say(false, L.T("safe.on"), "", null); });
    part(() => {
      if (!Paths.Writable(Paths.Data)) say(false, L.T("start.nowrite", Paths.Data), "", null);
      else say(true, L.T("check.save"), "", null);
      if (Paths.Fleeting(Paths.Exe)) say(false, L.T("start.temp", AppInfo.Name), "", null);
    });
    part(() => {
      int n = Library.Games().Count;
      if (n == 0) say(false, L.T("empty.title"), L.T("check.nogames"), () => Help.Settle(w, "library"));
      else
        say(true, L.T("check.games", n), string.Join("   ·   ", Library.All.Where(g => !g.IsApp).GroupBy(g => g.Store).OrderByDescending(g => g.Count())
            .Select(g => Stores.NameOf(g.Key) + " " + g.Count())), null);
      foreach (string f in Settings.List("folders"))
        if (!Directory.Exists(f)) say(false, f, L.T("folder.missing"), () => Help.Settle(w, "library"));
    });
    part(() => {
      var p = Pads.List;
      if (p.Count == 0) say(false, L.T("pad.none"), L.T("pad.none.help"), () => Help.Settle(w, "pad"));
      foreach (var x in p) say(true, L.T("pad.on", x.Name), "", null);
    });
    part(() => {
      if (!Settings.Bool("online")) say(false, L.T("wish.offline"), "", () => Help.Settle(w, "library"));
      else {
        bool good = false;
        try { if (Net.Allowed) good = Net.Get("https://api.steampowered.com/ISteamWebAPIUtil/GetServerInfo/v1/") != ""; }
        catch (System.Net.WebException e) { Log.Write("check: " + e.Message); }
        say(good, L.T(good ? "check.net" : "check.nonet"), good ? "" : L.T("check.nonet.help"), null);
      }
    });
    part(() => {
      string now = Audio.Default();
      var o = Audio.All().FirstOrDefault(x => string.Equals(x.Id, now, StringComparison.OrdinalIgnoreCase));
      if (o == null) say(false, L.T("sound.none"), "", null);
      else if (Audio.Muted || Audio.Level == 0) say(false, L.T("check.silent"), o.Name, () => { Audio.Muted = false; if (Audio.Level < 20) Audio.Level = 20; w.Open(Page(w)); });
      else say(true, L.T("sound.now", o.Name), "", null);
    });
    part(() => {
      foreach (string d in Drives()) {
        long free = new DriveInfo(d).AvailableFreeSpace;
        bool good = free >= Little;
        say(good, L.T("room.free", d.TrimEnd('\\'), Disk.Say(free)), good ? "" : L.T("check.room"), () => w.Open(Disk.Page(w)));
      }
    });
    part(() => { bool good = level > 0; say(good, L.T(good ? "check.card" : "check.nocard"), good ? "" : L.T("check.nocard.help"), () => Help.Settle(w, "speed")); });
    part(() => {
      string f = Paths.In("log.txt"), day = Settings.Stamp(DateTime.Now, "yyyy-MM-dd");
      int n = File.Exists(f) ? Report.Errors(File.ReadAllLines(f, Encoding.UTF8).Where(x => x.StartsWith(day, StringComparison.Ordinal)), 99).Count : 0;
      say(n == 0, n == 0 ? L.T("check.noerrors") : L.T("check.errors", n), n == 0 ? "" : L.T("about.report"), () => Report.Copy(w));
    });
    int bad = l.Count(x => x.Icon == Bad);
    return new Sheet { Under = bad == 0 ? L.T("check.fine") : L.T("check.bad", bad), Lines = l.OrderBy(x => x.Icon == Bad ? 0 : 1).ToList() };
  }
  // The disk of Windows, of the settings, and the ones with games
  static List<string> Drives() {
    return Library.All.Select(g => g.Dir).Concat(new[] { Environment.SystemDirectory, Paths.Data }).Where(J.GoodWay)
        .Select(x => Path.GetPathRoot(x).ToUpperInvariant()).Where(x => x.Length == 3).Distinct().OrderBy(x => x)
        .Where(x => new DriveInfo(x).IsReady).ToList();
  }
}

// "Do not disturb": messages that nobody asked for wait. Answers to a pressed button are always shown
static class Dnd {
  public static bool On { get { return Settings.Bool("dnd") || Settings.Bool("dndGames") && Runner.Now != null; } }
}
}
