// A copy of the settings in one zip file: for a new PC or before reinstalling Windows.
// Inside: settings, the game list with everything the user changed, wishes, play time, own themes, translations and pictures.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace YakL {

static class Backup {
  static readonly string[] Files = {
    "settings.json", "library.json", "wishes.json", "played.json", "saves.json"
  }, Dirs = { "themes", "lang", "art" };
  const long Most = 1L << 30;

  // Returns the path of the new file
  public static string Save(string folder, DateTime now, bool art = true) {
    string to = Path.Combine(folder, AppInfo.Name + " " + Settings.Stamp(now) + ".zip");
    var l = Files.Where(f => File.Exists(Paths.In(f))).ToList();
    foreach (string d in Dirs.Where(d => art || d != "art"))
      if (Directory.Exists(Paths.In(d)))
        l.AddRange(Directory.GetFiles(Paths.In(d), "*", SearchOption.AllDirectories)
            .Select(f => f.Substring(Paths.Data.Length + 1)));
    try {
      using (var z = new ZipArchive(File.Create(to), ZipArchiveMode.Create))
        foreach (string f in l.Where(Allowed))
          // the file may be replaced by a newer one at this very moment
          using (var from = new FileStream(Paths.In(f), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
          using (var o = z.CreateEntry(f.Replace('\\', '/')).Open()) from.CopyTo(o);
    } catch { try { File.Delete(to); } catch { } throw; }      // half a copy is worse than none
    return to;
  }

  // ---------- every week, by itself ----------
  const int Keep = 5;
  static string Own { get { return Paths.In("copies"); } }
  public static DateTime When(string file) {
    var m = System.Text.RegularExpressions.Regex.Match(Path.GetFileName(file), @"\d{4}-\d\d-\d\d \d\d-\d\d-\d\d");
    DateTime t;
    return m.Success && DateTime.TryParseExact(m.Value, "yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture,
        System.Globalization.DateTimeStyles.None, out t) ? t : DateTime.MinValue;
  }
  // The newest first
  public static List<string> Copies {
    get {
      return !Directory.Exists(Own) ? new List<string>()
          : Directory.GetFiles(Own, "*.zip").Where(f => When(f) != DateTime.MinValue).OrderByDescending(When).ToList();
    }
  }
  // Returns the new file, or null when it is not the time yet
  public static string Weekly(DateTime now) {
    if (!Settings.Bool("backupWeekly") || Settings.Bool("firstRun")) return null;
    var l = Copies;
    // a copy "from the future" was made while the clock was wrong
    if (l.Any(f => When(f) <= now.AddDays(1) && (now - When(f)).TotalDays < 7)) return null;
    Directory.CreateDirectory(Own);
    long art = Directory.Exists(Paths.Art) ? new DirectoryInfo(Paths.Art).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
    string to = Save(Own, now, art < 50 << 20);
    foreach (string f in Copies.Where(f => f != to).Skip(Keep - 1)) File.Delete(f);
    return to;
  }
  public static void Choose(Win w) {
    var l = Copies;
    if (l.Count == 0) { w.Toast(L.T("backup.none")); return; }
    w.Show(Popup.Menu(L.T("backup.auto"), l.Take(Keep).Select(f => new Entry {
      Icon = "\uE81C", Text = L.Date(When(f), true) + ", " + When(f).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
      Do = () => Sure(w, f)
    })));
  }
  // The file may come from anywhere, so only known names are taken out of it
  public static bool Allowed(string name) {
    name = name.Replace('\\', '/');
    if (Files.Contains(name)) return true;
    var p = name.Split('/');
    if (p.Length < 2 || p.Length > 3 || !Dirs.Contains(p[0])) return false;
    if (p.Any(x => x.Trim('.', ' ') == "" || x.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)) return false;
    string e = Path.GetExtension(name).ToLowerInvariant();
    return p[0] == "art" ? e == ".png" || e == ".jpg" : e == ".json";
  }
  // Returns a text key of the problem, or null when everything is in its place
  public static string Restore(string zip) {
    var got = new Dictionary<string, byte[]>();
    try {
      using (var s = File.OpenRead(zip))
      using (var z = new ZipArchive(s, ZipArchiveMode.Read)) {
        if (z.Entries.Sum(x => x.Length) > Most) return "backup.wrong";
        long left = Most;      // the sizes written in an archive may be a lie
        foreach (var x in z.Entries.Where(x => Allowed(x.FullName)))
          using (var from = x.Open()) { byte[] b = Net.Read(from, left); left -= b.Length; got[x.FullName] = b; }
      }
      foreach (string f in Files) if (got.ContainsKey(f)) J.Parse(new UTF8Encoding(false).GetString(got[f]).TrimStart('\uFEFF'));
    } catch (Exception e) { Log.Error("backup", e); return "backup.wrong"; }
    if (!got.ContainsKey("settings.json") && !got.ContainsKey("library.json")) return "backup.wrong";
    // What is here now is kept too, in case the wrong file was chosen
    string safe = Paths.In("before restoring");
    Directory.CreateDirectory(safe);
    Save(safe, DateTime.Now);
    foreach (var x in got) {
      string f = Paths.In(x.Key.Replace('/', '\\'));
      Directory.CreateDirectory(Path.GetDirectoryName(f));
      File.WriteAllBytes(f, x.Value);
    }
    Settings.Load();
    Settings.Quiet("firstRun", false);
    Settings.Quiet("lastVersion", AppInfo.Version);
    Settings.Quiet("headsetTool", "");      // a program is never started because of a file from elsewhere
    Played.Forget();
    Library.Load();
    Settings.Tell("*");
    return null;
  }
  public static void AskSave(Win w) {
    Menus.AskFolder(w, L.T("backup.where"), d => {
      try { w.Toast(L.T("backup.saved", Save(d, DateTime.Now))); }
      catch (Exception e) { Log.Error("backup", e); w.Toast(L.T("backup.failed")); }
    });
  }
  public static void AskRestore(Win w) {
    Menus.OpenFile(w, L.T("backup.restore"), "*.zip", f => Sure(w, f));
  }
  static void Sure(Win w, string f) {
    w.Show(Popup.Ask(L.T("backup.restore"), L.T("backup.ask"), L.T("backup.yes"), () => {
      string bad;
      try { bad = Restore(f); } catch (Exception e) { Log.Error("backup", e); bad = "backup.failed"; }
      w.Rescan(false);
      w.Later(() => w.Toast(L.T(bad ?? "done")));      // the window is drawn again first, a message would go with the old one
    }));
  }
}
}
