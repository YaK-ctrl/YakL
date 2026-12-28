// What a game may ask for besides its own start: another sound output, and a program that starts together with it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace YakL {

static class Together {
  static readonly object gate = new object();
  static string back = "", ours = "";      // the output before the game, the output of the game
  public static Func<string> Now = Audio.Default;
  public static Func<string, bool> Use = Audio.Use;

  public static void Before(Game g) {
    if (AsXbox.For(g) && !Test.NoDialogs) AsXbox.Start();
    lock (gate) {
      if (g.Sound != "") {
        string now = Now();
        if (now != "" && !Equal(now, g.Sound) && Use(g.Sound)) {
          if (back == "") back = now;
          ours = g.Sound;
          Log.Write("sound for the game");
        }
      }
    }
    if (g.With != "" && !Test.NoDialogs)
      try {
        if (!File.Exists(g.With)) Log.Write("program together with the game is missing: " + g.With);
        else if (!Runner.IsRunning(Real(g.With)))
          Process.Start(new ProcessStartInfo(g.With) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(g.With) });
      } catch (Exception e) { Log.Error("together", e); }
  }
  // A shortcut never runs itself: the program behind it does
  public static string Real(string file) {
    if (!file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return file;
    string exe, args, work;
    Shortcut.Read(file, out exe, out args, out work);
    return exe == "" ? file : exe;
  }
  // The sound returns only when nobody has chosen another output in the meantime
  public static void After() {
    AsXbox.Stop();
    lock (gate) {
      if (back == "") return;
      if (Equal(Now(), ours)) Use(back);
      back = ours = "";
    }
  }
  static bool Equal(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

  public static void SoundMenu(Win w, Game g) {
    var l = new List<Entry> { new Entry { Text = L.T("start.sound.same"), Check = () => g.Sound == "", Do = () => Set(w, g, "") } };
    l.AddRange(Audio.All().Select(o => new Entry {
      Icon = o.Icon, Text = o.Name, Check = () => Equal(o.Id, g.Sound), Do = () => Set(w, g, o.Id)
    }));
    w.Show(Popup.Menu(L.T("start.sound"), l));
  }
  static void Set(Win w, Game g, string id) { g.Sound = id; Library.Keep(g); w.Toast(L.T("done")); }
  public static string SoundName(Game g) {
    if (g.Sound == "") return "";
    var o = Audio.All().FirstOrDefault(x => Equal(x.Id, g.Sound));
    return o == null ? "?" : o.Name;
  }
  public static void WithMenu(Win w, Game g) {
    if (g.With != "") { g.With = ""; Library.Keep(g); w.Toast(L.T("start.with.off")); return; }
    Menus.OpenFile(w, L.T("start.with"), "*.exe;*.lnk;*.bat;*.cmd", f => { g.With = f; Library.Keep(g); w.Toast(L.T("done")); }, null);
  }
}
}
