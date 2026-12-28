// The user's own screenshots of a game: Steam, the Game Bar of Windows, NVIDIA, AMD, GOG Galaxy and the folder of the game.
// They are only looked at. Nothing is moved, and nothing is sent anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace YakL {

static class Shots {
  const int Most = 500;
  public static string Videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
      Photos = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
      Docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

  static IEnumerable<string> In(string dir) {
    if (dir == "" || !Directory.Exists(dir)) return new string[0];
    try {
      return Directory.GetFiles(dir).Where(f => Regex.IsMatch(f, @"\.(png|jpe?g)$", Rx.Any));
    } catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException) return new string[0]; throw; }
  }
  static IEnumerable<string> Folders_(string dir) {
    if (dir == "" || !Directory.Exists(dir)) return new string[0];
    try { return Directory.GetDirectories(dir); }
    catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException) return new string[0]; throw; }
  }
  // The newest first
  public static List<string> Find(Game g, string steam) {
    var names = new[] { g.Name, g.OwnName, Path.GetFileName(g.Dir.TrimEnd('\\')) }.Select(Text.Norm).Where(x => x.Length > 3)
        .Distinct().ToList();
    var r = new List<string>();
    string id = g.AppId;
    if (id != "" && steam != "")
      foreach (string user in Folders_(Path.Combine(steam, "userdata")))
        r.AddRange(In(Path.Combine(user, @"760\remote", id, "screenshots")));
    // Programs that keep a folder for every game
    foreach (string root in new[] {
      Path.Combine(Videos, "NVIDIA"), Path.Combine(Videos, "Radeon ReLive"), Videos, Photos, Path.Combine(Photos, "Screenshots"),
      Path.Combine(Docs, @"GOG Galaxy\Screenshots")
    })
      foreach (string d in Folders_(root)) if (names.Contains(Text.Norm(Path.GetFileName(d)))) r.AddRange(In(d));
    // The Game Bar writes the title of the window and then the date into the name of the file
    foreach (string f in In(Path.Combine(Videos, "Captures"))) {
      string n = Text.Norm(Path.GetFileNameWithoutExtension(f));
      if (names.Any(x => n.StartsWith(x) && n.Length > x.Length && char.IsDigit(n[x.Length]))) r.Add(f);
    }
    if (g.Dir != "" && !Folders.Shared(g.Dir)) r.AddRange(In(Path.Combine(g.Dir, "Screenshots")));
    return r.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(f => File.GetLastWriteTimeUtc(f)).Take(Most).ToList();
  }
  public static void Open(Win w, Game g) {
    var from = w.TopScreen;
    Work.Run("screenshots", () => {
      var l = Find(g, SteamStore.Root);
      w.Later(() => {
        if (w.TopScreen != from) return;      // the user has already gone somewhere else
        if (l.Count == 0) w.Toast(L.T("shots.none"));
        else w.Push(new Viewer(w, l, 0, g));
      });
    });
  }
  public static void Menu(Win w, Game g, string file) {
    w.Show(Popup.Menu(L.T("shots.title"), new[] {
      new Entry { Icon = "\uE8B9", Text = L.T("shots.hero"), Do = () => {
        if (Menus.SetArt(w, g, "hero", file)) w.Toast(L.T("done"));
      } },
      new Entry { Icon = "\uE8B7", Text = L.T("shots.folder"), Do = () => Runner.Explore(Path.GetDirectoryName(file)) }
    }));
  }
}
}