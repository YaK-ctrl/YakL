// Copies of game saves (off by default): made after a game is closed, kept in the launcher's own folder, five for each game.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace YakL {

class SaveCopy {
  public string Dir; public DateTime When; public long Size; public int Files; public string Mark; public List<string> From;
}

static class Saves {
  const int Keep = 5;
  const long Most = 1L << 30;
  const string Stamp = "yyyy-MM-dd HH-mm-ss";
  static readonly object gate = new object();
  static string Special(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
  static readonly string Me = Special(Environment.SpecialFolder.UserProfile),
      Docs = Special(Environment.SpecialFolder.MyDocuments);
  // Where Windows games usually keep saves. The tests put their own folders here
  public static string[] Places = {
    Special(Environment.SpecialFolder.LocalApplicationData), Path.Combine(Me, @"AppData\LocalLow"),
    Special(Environment.SpecialFolder.ApplicationData), Docs, Path.Combine(Docs, "My Games"), Path.Combine(Me, "Saved Games"),
    Special(Environment.SpecialFolder.CommonDocuments)
  };
  static string Root { get { return Paths.In("saves"); } }
  static string Chosen { get { return Paths.In("saves.json"); } }
  static string DirOf(Game g) { return Path.Combine(Root, Paths.Safe(g.Id)); }

  // ---------- where the saves are ----------
  static readonly Regex Junk = new Regex(Folders.Crasher + @"|\\crash(es)?\\|\.(log|dmp|tmp)$|\\logs?\\|cache|\\unity\\|analytics|sentry|webview",
      Rx.Any), Like = new Regex(@"save(?!d\\)|slot|\.sav$|profile|campaign|progress", Rx.Any);
  static List<string> FilesOf(string dir) {
    var r = new List<string>(); var todo = new Stack<string>(); todo.Push(dir);
    while (todo.Count > 0) {
      string d = todo.Pop();
      foreach (string f in Directory.GetFiles(d)) if (!Junk.IsMatch(f.Substring(dir.Length))) r.Add(f);
      foreach (string s in Directory.GetDirectories(d))
        if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) == 0 && !Junk.IsMatch(s.Substring(dir.Length) + "\\"))
          todo.Push(s);
    }
    return r;
  }
  static bool HasSaves(string d) {
    try { return FilesOf(d).Any(f => Like.IsMatch(f.Substring(d.Length))); } catch (Exception) { return false; }
  }
  // Never a whole system or shared folder, and never the launcher's own one
  public static bool Allowed(string d) {
    if (string.IsNullOrEmpty(d) || !Path.IsPathRooted(d)) return false;
    d = Known.Full(d).TrimEnd('\\');
    if (d.Length < 5) return false;
    var shared = Places.Concat(Settings.List("folders")).Concat(new[] {
      Me, Docs, Special(Environment.SpecialFolder.DesktopDirectory), Paths.Data
    }).Where(x => x != "");
    if (shared.Any(x => Folders.Under(x, d) || string.Equals(x.TrimEnd('\\'), d, StringComparison.OrdinalIgnoreCase)))
      return false;
    return !new[] { Special(Environment.SpecialFolder.Windows), Paths.Data }.Any(x => Folders.Under(d, x));
  }
  public static void Choose(Game g, string dir) {
    lock (gate) {
      var d = J.Load(Chosen) as Dictionary<string, object> ?? new Dictionary<string, object>(); d[g.Id] = dir; J.Save(Chosen, d);
    }
  }
  // Only an exact name counts: a wrong folder is worse than none, and the right one can be chosen by hand
  public static List<string> Find(Game g) {
    string own = J.Str(J.Load(Chosen), g.Id);
    if (own != "") return Directory.Exists(own) && Allowed(own) ? new List<string> { own } : new List<string>();
    var names = new HashSet<string>();
    Action<string> add = s => {
      s = Text.Norm(Regex.Replace(s ?? "", @"[-_ ]?(win64|win32|wingdk)?[-_ ]?shipping$", "", Rx.Any));
      if (s.Length > 3) names.Add(s);
    };
    add(g.Name);
    add(g.OwnName);
    if (g.Dir != "") add(Path.GetFileName(g.Dir.TrimEnd('\\')));
    if (g.Exe != "" && g.Rom == "" && !g.Client) {      // the folder of a store or of an emulator is not a save
      // Unreal: the name of the project
      add(Path.GetFileNameWithoutExtension(g.Exe));
      string at = Path.GetDirectoryName(g.Exe);
      int b = at.IndexOf(@"\Binaries\", StringComparison.OrdinalIgnoreCase);
      if (b > 0) add(Path.GetFileName(at.Substring(0, b)));
      // Unity: the name of the product
      try {
        string info = Path.Combine(at, Path.GetFileNameWithoutExtension(g.Exe) + "_Data", "app.info");
        if (File.Exists(info)) add(File.ReadAllLines(info).Skip(1).FirstOrDefault());
      } catch (IOException) { }
    }
    var r = new List<string>(); Action<string, int> look = null; look = (root, deep) => {
      string[] l; try { l = Directory.GetDirectories(root); } catch (Exception) { return; }
      foreach (string d in l) {
        if (Places.Any(x => string.Equals(x, d, StringComparison.OrdinalIgnoreCase))) continue;
        if (names.Contains(Text.Norm(Regex.Replace(Path.GetFileName(d), " by .+$", "")))) {
          string s = Path.Combine(d, "Saved", "SaveGames"); r.Add(Directory.Exists(s) ? s : d);
        } else if (deep > 1) look(d, deep - 1);
      }
    }; foreach (string p in Places) if (p != "" && Directory.Exists(p)) look(p, 2);
    if (g.Dir != "")
      foreach (string n in new[] { "Save", "Saves", "SaveGame", "SaveGames", "Savegames" }) {
        string d = Path.Combine(g.Dir, n); if (Directory.Exists(d)) r.Add(d);
      }
    return r.Where(d => Allowed(d) && HasSaves(d)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  }

  // ---------- copies ----------
  public static List<SaveCopy> Of(Game g) {
    var r = new List<SaveCopy>(); string at = DirOf(g); if (!Directory.Exists(at)) return r;
    foreach (string d in Directory.GetDirectories(at)) {
      DateTime t;
      if (!DateTime.TryParseExact(Path.GetFileName(d), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
      object i = J.Load(Path.Combine(d, "info.json"));
      if (i != null)
        r.Add(new SaveCopy {
          Dir = d, When = t, Size = J.Num(i, "size"), Files = (int)J.Num(i, "files"), Mark = J.Str(i, "mark"),
          From = J.List(i, "from").Select(Convert.ToString).ToList()
        });
    }
    return r.OrderByDescending(x => x.When).ToList();
  }
  static void Wipe(string d) {
    if (!Folders.Under(d, Root) || !Directory.Exists(d)) return;
    foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
    Directory.Delete(d, true);
  }
  static void Put(string from, string to) {
    Directory.CreateDirectory(Path.GetDirectoryName(to));
    if (File.Exists(to)) File.SetAttributes(to, FileAttributes.Normal);
    File.Copy(from, to, true);
  }
  // Returns a text key: what happened
  public static string Copy(Game g, bool always) {
    lock (gate) try {
      var from = Find(g);
      if (from.Count == 0) return "saves.notfound";
      var files = from.Select(FilesOf).ToList();
      var info = files.SelectMany(x => x).Select(f => new FileInfo(f)).ToList();
      long size = info.Sum(f => f.Length);
      if (info.Count == 0) return "saves.notfound";
      if (size > Most) return "saves.big";
      if (new DriveInfo(Path.GetPathRoot(Paths.Data)).AvailableFreeSpace < size * 2 + (1L << 30)) return "saves.nospace";
      string mark = info.Count + "-" + size + "-" + info.Max(f => f.LastWriteTimeUtc).Ticks;
      var had = Of(g);
      if (!always && had.Count > 0 && had[0].Mark == mark) return "saves.same";
      string at = Path.Combine(DirOf(g), DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture)), part = at + ".part";
      if (Directory.Exists(at)) return "saves.same";
      Wipe(part);
      try {
        for (int k = 0; k < from.Count; k++)
          foreach (string f in files[k]) Put(f, Path.Combine(part, k.ToString(), f.Substring(from[k].TrimEnd('\\').Length + 1)));
        J.Save(Path.Combine(part, "info.json"), new Dictionary<string, object> {
          { "game", g.Title }, { "from", from.ToArray() }, { "size", size }, { "files", info.Count }, { "mark", mark }
        });
        Directory.Move(part, at);
      } catch { Wipe(part); throw; }
      // five copies, but big ones never take more than two gigabytes together
      int n = 0;
      long sum = 0;
      foreach (var x in Of(g)) { sum += x.Size; if (++n > Keep || n > 2 && sum > Most * 2) Wipe(x.Dir); }
      Log.Write("saves copied: " + g.Title + ", " + info.Count + " files");
      return "saves.done";
    } catch (Exception e) { Log.Error("saves " + g.Title, e); return "saves.failed"; }
  }
  // The present saves are copied first, so this can always be undone. Files that are not in the copy stay where they are
  public static string Restore(Game g, SaveCopy c) {
    if (g.Dir != "" && Runner.Inside(g.Dir).Count > 0) return "saves.running";
    if (c.From.Count == 0 || c.From.Any(d => !Allowed(d))) return "saves.failed";
    lock (gate) try {
      // the copy itself may be the oldest one and disappear below
      string hold = Path.Combine(Root, "restore.part");
      Wipe(hold);
      foreach (string f in Directory.GetFiles(c.Dir, "*", SearchOption.AllDirectories))
        Put(f, Path.Combine(hold, f.Substring(c.Dir.Length + 1)));
      string now = Copy(g, true); if (now != "saves.done" && now != "saves.notfound") { Wipe(hold); return "saves.failed"; }
      for (int k = 0; k < c.From.Count; k++) {
        string d = Path.Combine(hold, k.ToString());
        if (Directory.Exists(d))
          foreach (string f in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
            Put(f, Path.Combine(c.From[k], f.Substring(d.Length + 1)));
      }
      Wipe(hold);
      Log.Write("saves restored: " + g.Title);
      return "saves.restored";
    } catch (Exception e) { Log.Error("restore " + g.Title, e); return "saves.failed"; }
  }
  public static void After(Game g) { if (Settings.Bool("saves") && !g.IsApp && g.Store != "demo") Copy(g, false); }

  public static ListPage Page(Win w, Game g) {
    Action<Func<string>> run = a => {
      if (!Test.NoDialogs)
        Work.Run("saves", () => {
          string s = a(); w.Later(() => { if (w.TopScreen is ListPage) w.Open(Page(w, g)); w.Toast(L.T(s)); });
        });
    };
    return new ListPage(w, L.T("saves.title"), "", 0, () => {
      var from = Find(g);
      var r = new Sheet {
        Under = g.Title + "   ·   " + (from.Count == 0 ? L.T("saves.notfound") : string.Join("   ·   ", from))
      };
      if (from.Count > 0)
        r.Lines.Add(new Line {
          Icon = "\uE74E", Title = L.T("saves.now"), Note = L.T("saves.now.help"), Do = () => run(() => Copy(g, true))
        });
      foreach (var x in Of(g)) {
        var c = x;
        r.Lines.Add(new Line {
          Icon = "\uE81C", Title = L.Date(c.When, true) + ", " + c.When.ToString("HH:mm", CultureInfo.InvariantCulture),
          Note = L.T("saves.files", c.Files),
          Side = Disk.Say(c.Size), Do = () => w.Show(Popup.Ask(L.T("saves.back"), L.T("saves.back.ask"), L.T("saves.back"),
          () => run(() => Restore(g, c))))
        });
      }
      r.Lines.Add(new Line { Icon = "\uE8B7", Title = L.T("saves.choose"), Note = L.T("saves.choose.help"), Do = () => {
        Menus.AskFolder(w, L.T("saves.choose"), d => {
          if (!Allowed(d)) { w.Toast(L.T("saves.wrong")); return; }
          Choose(g, d);
          w.Open(Page(w, g));
        });
      } });
      return r;
    });
  }
}
}
