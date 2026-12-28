// Choosing programs, files and folders without a mouse: the windows of Windows itself do not listen to a controller.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace YakL {

static class Picker {
  // ---------- programs from the Start menu ----------
  static readonly Regex Junk = new Regex(@"unins|удалить|readme|help|manual|справка|website|веб-сайт|release notes|documentation"
      + @"|license|лицензия|changelog|repair|safe mode|command prompt|developer|debug|configure|diagnos|^administrative tools$",
      Rx.Any);
  public static string[] Menus_ = {
    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
        Environment.GetFolderPath(Environment.SpecialFolder.Programs)
  };
  static void Walk(string d, int deep, List<string> r) {
    if (deep > 4 || !Directory.Exists(d)) return;
    try {
      r.AddRange(Directory.GetFiles(d, "*.lnk"));
      foreach (string s in Directory.GetDirectories(d))
        if (!Regex.IsMatch(Path.GetFileName(s), @"^(Administrative Tools|Accessibility|Windows PowerShell|Startup|System Tools)$",
            Rx.Any)) Walk(s, deep + 1, r);
    } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
  }
  public static List<string> Programs() {
    var r = new List<string>();
    foreach (string m in Menus_) if (m != "") Walk(m, 0, r);
    return r.Where(f => !Junk.IsMatch(Path.GetFileNameWithoutExtension(f)))
        .GroupBy(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant()).Select(g => g.First())
          .OrderBy(f => Text.Order(Path.GetFileNameWithoutExtension(f)), StringComparer.CurrentCultureIgnoreCase).ToList();
  }
  // A tick puts a program into the section, the second press takes it out
  public static ListPage ProgramsPage(Win w, bool tab = false) {
    ListPage page = null;
    page = new ListPage(w, L.T("apps.add"), L.T("pick.empty"), 0, () => {
      var r = new Sheet { Under = L.T("pick.programs") };
      int n = Library.Apps.Count;
      if (n > 0)
        r.Lines.Add(new Line { Icon = "\uE73E", Title = L.T("apps.show", n), Do = () => w.GoTab("apps") });
      r.Lines.Add(new Line {
        Icon = "\uE8E5", Title = L.T("pick.other"), Note = L.T("pick.other.help"), Do = () => Menus.PickFile(w, true)
      });
      foreach (string f in Programs()) {
        string one = f, name = Path.GetFileNameWithoutExtension(f);
        Func<Game> mine = () => Library.Apps.FirstOrDefault(g => Text.Norm(g.Title) == Text.Norm(name));
        r.Lines.Add(new Line {
          File = one, Icon = "\uECAA", Title = name, Box = mine() != null, Do = () => {
            var g = mine();
            if (g == null) w.AddFile(one, true); else if (g.Store == "manual") Library.RemoveManual(g);
            page.Again();
          }
        });
      }
      return r;
    }) { Tab = tab };
    return page;
  }

  // ---------- folders and files ----------
  public static bool Fits(string file, string mask) {
    string e = Path.GetExtension(file).ToLowerInvariant();
    return mask.Split(';').Any(m => m.StartsWith("*.") ? m.Substring(1).ToLowerInvariant() == e
        : Regex.IsMatch(Path.GetFileName(file), "^" + Regex.Escape(m).Replace("\\*", ".*") + "$", Rx.Any));
  }
  // mask null: a folder is chosen, otherwise a file. An empty path shows the drives
  public static Sheet Look(Win w, string title, string at, string mask, Action<string> done) {
    var r = new Sheet { Under = at == "" ? title : title + "   ·   " + at };
    Action<string> go = d => w.Swap(Page(w, title, d, mask, done));
    if (at == "") {
      foreach (string d in Known.AllDrives())
        r.Lines.Add(new Line { Icon = "\uEDA2", Title = d, Do = () => go(d) });
      foreach (var sf in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
          Environment.SpecialFolder.UserProfile }) {
        string p = Environment.GetFolderPath(sf);
        if (p != "") r.Lines.Add(new Line { Icon = "\uE8B7", Title = Path.GetFileName(p), Note = p, Do = () => go(p) });
      }
      return r;
    }
    if (mask == null && at.Length > 3)
      r.Lines.Add(new Line { Icon = "\uE73E", Title = L.T("pick.this"), Note = at, Do = () => { w.Back_(); done(at); } });
    string up = Path.GetDirectoryName(at) ?? "";
    r.Lines.Add(new Line { Icon = "\uE74A", Title = L.T("pick.up"), Note = up, Do = () => go(up) });
    try {
      foreach (string d in Directory.GetDirectories(at).OrderBy(Text.Order, StringComparer.CurrentCultureIgnoreCase)) {
        if ((File.GetAttributes(d) & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
        string one = d;
        r.Lines.Add(new Line { Icon = "\uE8B7", Title = Path.GetFileName(d), Do = () => go(one) });
      }
      if (mask != null)
        foreach (string f in Directory.GetFiles(at).Where(x => Fits(x, mask))
          .OrderBy(Text.Order, StringComparer.CurrentCultureIgnoreCase)) {
          string one = f;
          r.Lines.Add(new Line {
            File = one, Icon = "\uE8A5", Title = Path.GetFileName(f), Do = () => { w.Back_(); done(one); }
          });
        }
    } catch (Exception e) {
      if (!(e is IOException || e is UnauthorizedAccessException)) throw;
      r.Under = L.T("pick.closed", at);
    }
    return r;
  }
  public static ListPage Page(Win w, string title, string at, string mask, Action<string> done) {
    return new ListPage(w, L.T(mask == null ? "pick.folder" : "pick.file"), "", 0, () => Look(w, title, at, mask, done));
  }
}
}
