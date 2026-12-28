// Interface texts. Built-in files: src\lang\*.json. A file with the same name in a "lang" folder
// next to the exe replaces or adds a language, so translating needs no programming.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace YakL {

static class L {
  static readonly object gate = new object();
  static Dictionary<string, Dictionary<string, object>> all; static Dictionary<string, object> now, en;
  public static string Code { get; private set; }
  public static CultureInfo Culture = CultureInfo.InvariantCulture;

  static void Read() {
    all = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
    var a = System.Reflection.Assembly.GetExecutingAssembly();
    foreach (string n in a.GetManifestResourceNames().Where(x => x.StartsWith("lang.") && x.EndsWith(".json")))
      using (var r = new StreamReader(a.GetManifestResourceStream(n), Encoding.UTF8))
        all[n.Substring(5, n.Length - 10)] = (Dictionary<string, object>)J.Parse(r.ReadToEnd());
    foreach (string dir in new[] { Path.Combine(Paths.ExeDir, "lang"), Paths.In("lang") })
      if (Directory.Exists(dir)) foreach (string f in Directory.GetFiles(dir, "*.json")) try {
      var d = J.Parse(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>;
      if (d == null) continue;
      string c = Path.GetFileNameWithoutExtension(f);
      Dictionary<string, object> had;
      if (all.TryGetValue(c, out had)) foreach (var x in d) had[x.Key] = x.Value; else all[c] = d;
    } catch (Exception e) { Log.Error("language " + Path.GetFileName(f), e); }
  }
  // Empty code: the language of Windows, English when there is no translation
  public static void Use(string code) {
    lock (gate) {
      if (all == null) Read();
      en = all["en"];
      if (string.IsNullOrEmpty(code)) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
      if (!all.ContainsKey(code)) code = "en";
      Code = code;
      now = all[code];
      try { Culture = CultureInfo.GetCultureInfo(code); } catch { Culture = CultureInfo.InvariantCulture; }
    }
  }
  public static List<KeyValuePair<string, string>> List {
    get {
      lock (gate) {
        if (all == null) Read();
        return all.Select(x => new KeyValuePair<string, string>(x.Key, J.Str(x.Value, "_name"))).OrderBy(x => x.Key).ToList();
      }
    }
  }
  public static Dictionary<string, object> Raw(string code) { lock (gate) { if (all == null) Read(); return all[code]; } }
  public static string Steam { get { string s = T("_steam"); return s == "_steam" ? "english" : s; } }
  public static string T(string key, params object[] a) {
    if (now == null) Use("");
    object v;
    if (!now.TryGetValue(key, out v) && !en.TryGetValue(key, out v)) return key;
    string s = Convert.ToString(v);
    if (a.Length == 0) return s;
    try { return string.Format(Culture, s, a); } catch (FormatException) { return s; }
  }
  public static string Hours(long sec) {
    if (sec < 60) return T("time.none");
    if (sec < 3600) return T("time.min", sec / 60);
    double h = sec / 3600.0;
    return T("time.hours", h < 10 ? h.ToString("0.#", Culture) : Math.Round(h).ToString("0", Culture));
  }
  public static string Ago(long unix) {
    if (unix <= 0) return T("ago.never"); var d = Library.FromUnix(unix); int days = (DateTime.Today - d.Date).Days;
    if (days <= 0) return T("ago.today");
    if (days == 1) return T("ago.yesterday");
    if (days < 7) return T("ago.days", days);
    return Date(d, d.Year != DateTime.Today.Year);
  }
  // 7 November, 7. November, 7 de noviembre: every language writes it in its own way
  public static string Date(DateTime d, bool year) {
    try { return d.ToString(T(year ? "_dateYear" : "_date"), Culture); } catch (FormatException) { return d.ToString("d", Culture); }
  }
}
}
