// New versions. The file of a release is downloaded only after "Update now", checked, and takes the place of the running one.
// Whatever does not fit leaves the old version as it was.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;

namespace YakL {

class Release { public string Tag = "", Url = "", Sum = "", Notes = ""; }

static class Updates {
  const int Most = 100 << 20;
  // "v1.2.3" is newer than "1.2"
  public static bool Newer(string tag, string have) {
    Version a = Number(tag), b = Number(have);
    return a != null && b != null && a > b;
  }
  static Version Number(string s) {
    var m = Regex.Match(s ?? "", @"^\s*v?(\d{1,5})\.(\d{1,5})(?:\.(\d{1,5}))?\s*$", Rx.Any);
    return m.Success ? new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value),
        m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0) : null;
  }
  // A finished release that is newer than this copy, otherwise null
  public static Release Read(string json, string have) {
    object o = J.Parse(json);
    string tag = J.Str(o, "tag_name").Trim(), body = J.Str(o, "body");
    if (J.Bool(o, "draft") || J.Bool(o, "prerelease") || !Newer(tag, have)) return null;
    var r = new Release { Tag = tag, Notes = Plain(body) };
    var file = J.List(o, "assets").FirstOrDefault(x => J.Str(x, "name") == AppInfo.Name + ".exe");
    string url = J.Str(file, "browser_download_url");
    if (url.StartsWith("https://github.com/" + AppInfo.Repo + "/releases/download/", StringComparison.OrdinalIgnoreCase)) r.Url = url;
    // The sum is written by GitHub itself and in the notes. When both are there, they have to be the same
    string own = Hex(J.Str(file, "digest"), @"^sha256:\s*"), said = Hex(body, @"SHA-?256\W{1,6}");
    r.Sum = own == "" ? said : said == "" || said == own ? own : "";
    return r;
  }
  static string Hex(string s, string before) {
    var m = Regex.Match(s, before + "([0-9a-f]{64})(?![0-9a-f])", Rx.Any);
    return m.Success ? m.Groups[1].Value.ToLowerInvariant() : "";
  }
  // Notes of a release as a few plain lines
  static string Plain(string body) {
    var l = body.Replace("\r", "").Split('\n').Where(x => !Regex.IsMatch(x, "SHA-?256", Rx.Any))
        .Select(x => Regex.Replace(Regex.Replace(x, @"^\s*(?:#+|[-*])\s+", ""), @"[*`_]{1,3}", "").Trim()).Where(x => x != "").Take(6);
    string s = string.Join("\n", l);
    return s.Length > 500 ? s.Substring(0, 500).TrimEnd() + "…" : s;
  }
  public static bool Can { get { return Regex.IsMatch(AppInfo.Repo, @"^[\w.-]+/[\w.-]+$"); } }
  public static string Site { get { return "https://github.com/" + AppInfo.Repo + "/releases/latest"; } }
  // The version that was told about and is still not installed
  public static string Waiting { get { string s = Settings.Str("updateSeen"); return Newer(s, AppInfo.Version) ? s : ""; } }
  static string Ask(double days) {
    return Net.Cached("https://api.github.com/repos/" + AppInfo.Repo + "/releases/latest", "release.json", days);
  }
  // Slow: call from a background thread
  public static Release Find() {
    if (!Can || !Settings.Bool("updates")) return null;
    string s = Ask(3);
    return s == null ? null : Read(s, AppInfo.Version);
  }
  // Said once for every new version, later it is written in the settings
  public static void Start(Win w) {
    if (!Can || Test.NoDialogs) return;
    Work.Run("updates", () => {
      var r = Find();
      if (r == null || Settings.Str("updateSeen") == r.Tag) return;
      w.Later(() => {
        if (Settings.Bool("firstRun") || Dnd.On) return;
        Settings.Quiet("updateSeen", r.Tag);
        w.Toast(L.T("update.new", r.Tag), L.T("update.look"), () => Offer(w, r));
      });
    });
  }
  // Asked by the user
  public static void Look(Win w) {
    if (!Can || Test.NoDialogs) return;
    if (!Settings.Bool("online")) { w.Toast(L.T("wish.offline")); return; }
    w.Toast(L.T("list.wait"));
    Work.Run("updates", () => {
      string s = Ask(0);
      bool fresh = s != null && Net.Allowed;
      var r = fresh ? Read(s, AppInfo.Version) : null;
      w.Later(() => {
        if (r != null) { Settings.Quiet("updateSeen", r.Tag); Offer(w, r); } else w.Toast(L.T(fresh ? "update.none" : "update.noanswer"));
      });
    });
  }
  public static void Offer(Win w, Release r) {
    var l = new List<Entry>();
    bool self = Settings.Bool("updateSelf") && r.Url != "" && r.Sum != "";
    if (self) l.Add(new Entry { Icon = "\uE896", Text = L.T("update.now"), Do = () => Go(w, r) });
    l.Add(new Entry { Icon = "\uE774", Text = L.T("update.open"), Do = () => Runner.Web(Site) });
    l.Add(new Entry { Icon = "\uE711", Text = L.T("close"), Do = () => { } });
    var p = Popup.Menu(L.T("update.new", r.Tag), l);
    p.Text = r.Notes + (self ? (r.Notes == "" ? "" : "\n\n") + L.T("update.about") : "");
    w.Show(p);
  }

  // ---------- one button ----------
  public static Func<string, byte[]> Fetch = u => Net.Bytes(u);
  public static bool Again;      // the window is closing to open again as the new version
  static string New(string exe) { return exe + ".new"; }
  // Slow. The new file lies beside the program afterwards. Returns a text key of the problem, or null
  public static string Bring(Release r, string exe) {
    if (!Paths.Writable(Path.GetDirectoryName(exe))) return "update.nowrite";
    byte[] b = Fetch(r.Url);
    string sum;
    using (var h = SHA256.Create()) sum = BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
    if (b.Length > Most || r.Sum == "" || sum != r.Sum) { Log.Write("update: the sum is " + sum + ", expected " + r.Sum); return "update.wrong"; }
    File.WriteAllBytes(New(exe), b);
    if (Fits(New(exe), r.Tag)) return null;
    Drop(exe);
    return "update.wrong";
  }
  // The file is this program and has the promised version: otherwise it would be offered again and again
  public static bool Fits(string file, string tag) {
    var i = FileVersionInfo.GetVersionInfo(file);
    var v = Number(tag);
    return i.ProductName == AppInfo.Name && v != null && new Version(i.FileMajorPart, i.FileMinorPart, i.FileBuildPart) == v;
  }
  static void Drop(string exe) { try { File.Delete(New(exe)); } catch (Exception e) { Log.Error("update", e); } }
  public static void Put(string exe) {
    Guard.Remember(exe);      // the way back, if the new one cannot start
    Guard.Step(New(exe), exe);
  }
  static void Go(Win w, Release r) {
    if (Runner.Now != null) { w.Toast(L.T("saves.running")); return; }
    var p = Popup.Menu(L.T("update.new", r.Tag), new[] { new Entry { Text = L.T("cancel"), Do = () => { } } });
    p.Text = L.T("update.loading");
    w.Show(p);
    string exe = Paths.Exe;
    Work.Run("update", () => {
      string bad = "update.failed";
      try { bad = Bring(r, exe); } catch (Exception e) { Log.Error("update", e); }
      w.Later(() => {
        if (w.Pop != p) { if (bad == null) Drop(exe); return; }      // cancelled
        w.ClosePop();
        if (bad == null && Runner.Now != null) { Drop(exe); w.Toast(L.T("saves.running")); return; }
        if (bad == null)
          try { Put(exe); Log.Write("updated to " + r.Tag); Again = true; w.Close(); return; }
          catch (Exception e) { Log.Error("update", e); Drop(exe); bad = "update.failed"; }
        w.Toast(L.T(bad), L.T("update.open"), () => Runner.Web(Site));
      });
    });
  }
}

// What a new version brings: said once after an update, always there in the settings
static class WhatsNew {
  public static List<string> Lines(string version) {
    var r = new List<string>();
    for (int k = 1; ; k++) { string key = "new." + version + "." + k, s = L.T(key); if (s == key) return r; r.Add(s); }
  }
  // was: the version that ran here the last time
  public static bool Due(string was, string now) { return was != "" && Updates.Newer(now, was); }
  static void Done() { Settings.Quiet("lastVersion", AppInfo.Version); }
  public static void Start(Win w) {
    string was = Settings.Str("lastVersion");
    if (was == AppInfo.Version) return;
    if (!Due(was, AppInfo.Version) || !Settings.Bool("whatsNew") || Lines(AppInfo.Version).Count == 0) { Done(); return; }
    // Started minimized, or a game is running: when the window is looked at
    EventHandler look = null;
    look = (s, e) => {
      if (w.WindowState == WindowState.Minimized || Runner.Now != null || w.Pop != null || Dnd.On) return;
      w.StateChanged -= look;
      Done();
      w.Later(() => Show(w));
    };
    w.StateChanged += look;
    look(null, null);
  }
  public static void Show(Win w) {
    var p = Popup.Menu(L.T("new.title", AppInfo.Version), new[] { new Entry { Text = L.T("close"), Do = () => { } } });
    p.Text = string.Join("\n", Lines(AppInfo.Version).Select(x => "•  " + x));
    w.Show(p);
  }
}
}
