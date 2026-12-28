// Sharing themes: the colours in use go into one small file, a file from somebody else becomes a theme in the list.
// Only a name and six colours are ever taken out of such a file, everything else in it is thrown away.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;

namespace YakL {

static class ThemeFile {
  static readonly string[] Keys = { "background", "panel", "hover", "text", "muted", "accent" };
  const int Most = 64 * 1024;
  static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
  public static string Write(ThemeSet t, string name) {
    var c = new[] { t.Bg, t.Panel, t.Hover, t.Ink, t.Dim, t.Accent };
    return "{\r\n  \"name\": " + J.Text(name) + string.Concat(Keys.Select((k, n) => ",\r\n  \"" + k + "\": \"" + Hex(c[n]) + "\""))
        + "\r\n}\r\n";
  }
  // One short line without invisible signs: some of them turn the text around them
  public static string Name(string s) {
    var b = new StringBuilder();
    foreach (char c in s ?? "") {
      var k = char.GetUnicodeCategory(c);
      if (k == UnicodeCategory.Control || k == UnicodeCategory.Format || k == UnicodeCategory.LineSeparator
          || k == UnicodeCategory.ParagraphSeparator) b.Append(' ');
      else b.Append(c);
    }
    string r = System.Text.RegularExpressions.Regex.Replace(b.ToString(), " +", " ").Trim();
    if (r.Length <= 40) return r;
    return r.Substring(0, char.IsHighSurrogate(r[39]) ? 39 : 40).Trim();
  }
  static double Lum(Color c) {
    Func<byte, double> f = v => { double x = v / 255.0; return x <= .03928 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); };
    return .2126 * f(c.R) + .7152 * f(c.G) + .0722 * f(c.B);
  }
  // From 1, the same colour, to 21, black on white
  public static double Contrast(Color a, Color b) {
    double x = Lum(a), y = Lum(b);
    return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
  }
  // With such a theme nobody would find the way back to the settings
  public static bool Readable(ThemeSet t) {
    return new[] { t.Bg, t.Panel, t.Hover }.All(c => Contrast(t.Ink, c) >= 3) && Contrast(t.Accent, t.Panel) >= 1.2;
  }
  // A new name in the folder: nothing is written over
  static string Free(string dir, string name) {
    string f = Path.Combine(dir, Paths.Safe(name) + ".json");
    for (int k = 2; File.Exists(f); k++) f = Path.Combine(dir, Paths.Safe(name) + "-" + k + ".json");
    return f;
  }
  static string PathOf(string id) { return Paths.In("themes", id.Substring(5) + ".json"); }
  static ThemeSet Now { get { return Theme.All.FirstOrDefault(t => t.Id == Settings.Str("theme")) ?? Theme.All[0]; } }
  public static bool Own { get { return Now.Id.StartsWith("file:", StringComparison.Ordinal); } }

  // What is on the screen now, with the chosen accent. Returns the path of the new file
  public static string Save(string dir, string name) {
    var n = Now;
    Color a;
    if (!Theme.TryColor(Settings.Str("accent"), out a)) a = n.Accent;
    var t = new ThemeSet { Id = n.Id, Name = n.Name, Bg = n.Bg, Panel = n.Panel, Hover = n.Hover, Ink = n.Ink, Dim = n.Dim, Accent = a };
    name = Name(name);
    if (name == "") name = Theme.NameOf(t);
    string f = Free(dir, name);
    File.WriteAllText(f, Write(t, name), new UTF8Encoding(false));
    return f;
  }
  // Returns a text key of the problem, or null and the theme that is now in the list
  public static string Add(string file, out ThemeSet t) {
    t = null;
    try {
      if (new FileInfo(file).Length > Most) return "themes.wrong";
      string text = File.ReadAllText(file, Encoding.UTF8);
      object d = J.Parse(text);
      Color c;
      // Many other programs write .json files too
      if (Keys.Count(k => Theme.TryColor(J.Str(d, k), out c)) < 2) return "themes.wrong";
      t = Theme.FromJson(text, Path.GetFileNameWithoutExtension(file));
      if (t == null) return "themes.wrong";
      if (!Readable(t)) return "themes.unreadable";
      string name = Name(t.Name);
      if (name == "") name = "Theme";
      string clean = Write(t, name);
      // The same file for the second time
      foreach (var x in Theme.All.Where(x => x.Id.StartsWith("file:", StringComparison.Ordinal)))
        if (Write(x, x.Name) == clean) { t = x; return null; }
      string dir = Paths.In("themes");
      Directory.CreateDirectory(dir);
      string to = Free(dir, name);
      File.WriteAllText(to, clean, new UTF8Encoding(false));
      t = Theme.FromJson(clean, Path.GetFileNameWithoutExtension(to));
      return null;
    } catch (Exception e) { Log.Error("theme file", e); t = null; return "themes.wrong"; }
  }

  public static void AskSave(Win w) {
    w.Show(Popup.Input(L.T("themes.name"), Theme.NameOf(Now), s => Menus.AskFolder(w, L.T("backup.where"), d => {
      try { w.Toast(L.T("backup.saved", Save(d, s))); }
      catch (Exception e) { Log.Error("theme file", e); w.Toast(L.T("backup.failed")); }
    })));
  }
  public static void AskOpen(Win w) { Menus.OpenFile(w, L.T("themes.open"), "*.json", f => Open(w, f)); }
  static void Use(string theme, string accent) { Settings.Quiet("accent", accent); Settings.Set("theme", theme); }
  public static void Open(Win w, string file) {
    ThemeSet t;
    string bad = Add(file, out t), was = Settings.Str("theme"), accent = Settings.Str("accent");
    if (bad != null) { w.Toast(L.T(bad)); return; }
    Use(t.Id, "");
    // Later: the window is drawn again first
    w.Later(() => w.Toast(L.T("themes.added", t.Name), L.T("undo"), () => Use(was, accent)));
  }
  public static void Remove(Win w) {
    var t = Now;
    if (!Own) return;
    string f = PathOf(t.Id), accent = Settings.Str("accent");
    try {
      byte[] had = File.ReadAllBytes(f);
      File.Delete(f);
      Use("graphite", accent);
      w.Later(() => w.Toast(L.T("themes.removed", t.Name), L.T("undo"), () => {
        try { File.WriteAllBytes(f, had); Use(t.Id, accent); } catch (Exception e) { Log.Error("theme file", e); }
      }));
    } catch (Exception e) { Log.Error("theme file", e); w.Toast(L.T("backup.failed")); }
  }
}
}
