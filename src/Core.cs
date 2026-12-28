// Core helpers: paths, log, JSON, settings, network.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace YakL {

static class AppInfo {
  public const string Name = "YakL";      // the name everywhere in the program
  public const string Version = "1.0.0";
  public static string Repo = "YaK-ctrl/YakL";      // "owner/name" on GitHub: only then the app looks for new versions
}

// Where the app keeps its files. "portable.txt" next to the exe keeps everything in one folder.
static class Paths {
  static string data;
  public static string Exe { get { return System.Reflection.Assembly.GetExecutingAssembly().Location; } }
  public static string ExeDir { get { return Path.GetDirectoryName(Exe); } }
  public static string Data {
    get {
      if (data == null) data = File.Exists(Path.Combine(ExeDir, "portable.txt")) && Writable(Path.Combine(ExeDir, "data"))
        ? Path.Combine(ExeDir, "data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name);
      return data;
    }
    set { data = Path.GetFullPath(value); }
  }
  // Opened right from a browser or from inside an archive: Windows deletes such a copy sooner or later
  public static bool Fleeting(string exe) {
    return new[] { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") }
        .Any(t => Folders.Under(exe, t) || Folders.Under(Folders.Real(exe), Folders.Real(t)));
  }
  // The folder was named with --data: our shortcuts have to name it too
  public static bool Given;
  public static string Extra { get { return Given ? "--data " + Quote(Data) + " " : ""; } }
  // One argument of a command line. A backslash before the closing quote would swallow the quote
  public static string Quote(string s) { return "\"" + s + new string('\\', s.Length - s.TrimEnd('\\').Length) + "\""; }
  // Program Files and discs are read only: a portable copy there would forget everything
  public static bool Writable(string dir) {
    try {
      Directory.CreateDirectory(dir);
      string f = Path.Combine(dir, "write.tmp");
      File.WriteAllText(f, "");
      File.Delete(f);
      return true;
    } catch { return false; }
  }
  public static string Cache { get { return Path.Combine(Data, "cache"); } }
  public static string Art { get { return Path.Combine(Data, "art"); } }
  public static string In(params string[] parts) { return Path.Combine(new[] { Data }.Concat(parts).ToArray()); }
  public static string Safe(string s) {
    var b = new StringBuilder();
    foreach (char c in s ?? "") b.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.' ? c : '_');
    string r = b.ToString().Trim('.');
    if (r.Length > 80) r = r.Substring(0, 80) + "_" + Text.Hash(s).ToString("x8");
    return r == "" ? "_" : r;
  }
}

static class Log {
  static readonly object gate = new object();
  public static void Write(string s) {
    lock (gate) try {
      Directory.CreateDirectory(Paths.Data);
      string f = Paths.In("log.txt");
      if (File.Exists(f) && new FileInfo(f).Length > 512 * 1024) { File.Copy(f, Paths.In("log.old.txt"), true); File.Delete(f); }
      File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ", CultureInfo.InvariantCulture) + s + Environment.NewLine,
          Encoding.UTF8);
    } catch { }
  }
  public static void Error(string where, Exception e) { Write("ERROR " + where + ": " + e.GetType().Name + ": " + e.Message); }
}

// Upper and lower case are the same, in every language of Windows: in Turkish "I" is not the big "i"
static class Rx {
  public const System.Text.RegularExpressions.RegexOptions Any = System.Text.RegularExpressions.RegexOptions.IgnoreCase
      | System.Text.RegularExpressions.RegexOptions.CultureInvariant;
}
static class Text {
  // Name without case, punctuation and trademark signs: used to compare game names
  public static string Norm(string s) {
    var b = new StringBuilder();
    foreach (char c in (s ?? "").ToLowerInvariant()) if (char.IsLetterOrDigit(c)) b.Append(c);
    return b.ToString();
  }
  // For sorting: "Part 2" stands before "Part 10"
  public static string Order(string s) {
    return System.Text.RegularExpressions.Regex.Replace(s ?? "", "[0-9]{1,9}", m => m.Value.PadLeft(10, '0'));
  }
  // Stable between runs, unlike string.GetHashCode
  public static uint Hash(string s) { uint h = 2166136261; foreach (char c in s ?? "") { h ^= c; h *= 16777619; } return h; }
  public static string Plain(string html) {
    if (html == null) return "";
    string s = System.Text.RegularExpressions.Regex.Replace(html, @"<\s*(br|/p|/li|/h\d)[^>]*>", "\n",
        Rx.Any);
    s = System.Text.RegularExpressions.Regex.Replace(s, "<[^>]+>", "");
    s = WebUtility.HtmlDecode(s).Replace("\r", "").Replace("\t", " ");
    return System.Text.RegularExpressions.Regex.Replace(s, @"\n\s*\n\s*(\n\s*)*", "\n\n").Trim();
  }
}

static class J {
  static JavaScriptSerializer New() {
    return new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024, RecursionLimit = 200 };
  }
  public static object Parse(string s) { return New().DeserializeObject(s); }
  public static string Text(object o) { return New().Serialize(o); }
  public static object Get(object o, params string[] path) {
    foreach (string k in path) {
      var d = o as IDictionary<string, object>; if (d == null || !d.TryGetValue(k, out o)) return null;
    }
    return o;
  }
  public static string Str(object o, params string[] path) {
    o = Get(o, path); return o == null ? "" : Convert.ToString(o, CultureInfo.InvariantCulture);
  }
  // A path that Windows would not accept is the same as none
  static readonly char[] NoPath = Path.GetInvalidPathChars().Concat(new[] { '*', '?', '"', '<', '>', '|' }).ToArray();
  public static string Way(object o, string key) { string s = Str(o, key); return GoodWay(s) ? s : ""; }
  public static bool GoodWay(string s) {
    return s.Length > 2 && s.Length <= 255 && s.IndexOfAny(NoPath) < 0 && s.LastIndexOf(':') <= 1 && Path.IsPathRooted(s)
        && Path.GetDirectoryName(s) != null;
  }
  // The number of a game on Steam
  public static string Digits(object o, string key) {
    string s = Str(o, key);
    return s.Length <= 20 && s.All(c => c >= '0' && c <= '9') ? s : "";
  }
  public static long Num(object o, params string[] path) {
    double d;
    return double.TryParse(Str(o, path), NumberStyles.Any, CultureInfo.InvariantCulture, out d) && Math.Abs(d) < 9e18 ? (long)d
        : 0;
  }
  public static bool Bool(object o, params string[] path) { o = Get(o, path); return o is bool && (bool)o; }
  public static List<object> List(object o, params string[] path) {
    o = Get(o, path);
    var e = o as IEnumerable;
    return e == null || o is string || o is IDictionary ? new List<object>() : e.Cast<object>().ToList();
  }
  // Reads the file, or its backup if the file is damaged
  public static object Load(string f) {
    foreach (string p in new[] { f, f + ".bak" })
      try {
        if (File.Exists(p)) { object o = Parse(File.ReadAllText(p, Encoding.UTF8)); if (o != null) return o; }
      } catch (Exception e) { Log.Error("read " + Path.GetFileName(p), e); }
    return null;
  }
  // Written aside first, so a power cut never leaves half a file
  public static void Save(string f, object o) {
    Directory.CreateDirectory(Path.GetDirectoryName(f)); string tmp = f + ".tmp";
    File.WriteAllText(tmp, Text(o), new UTF8Encoding(false));
    if (File.Exists(f)) File.Replace(tmp, f, f + ".bak", true); else File.Move(tmp, f);
  }
}

static class Settings {
  static readonly object gate = new object();
  static Dictionary<string, object> values = new Dictionary<string, object>();
  public static event Action<string> Changed;
  public static readonly Dictionary<string, object> Defaults = new Dictionary<string, object> {
    { "firstRun", true }, { "language", "" }, { "demo", false }, { "online", true },
    // look
    { "theme", "graphite" }, { "accent", "" }, { "tile", "medium" }, { "backdrop", "game" }, { "wallpaper", "" },
        { "clock24", true },
    { "showHints", true }, { "showStoreBadge", true }, { "showNames", false },
    // performance: every effect has its own switch
    { "trailers", true }, { "trailerDelay", 4 }, { "trailerCacheMb", 512 }, { "animations", true }, { "liveBackdrop", true },
        { "sharpArt", true }, { "sounds", true },
    // library
    { "stores_off", "" }, { "folders", new object[0] }, { "sort", "recent" },
    // behaviour
    { "fullscreen", true }, { "windowAt", "" }, { "windowBig", false }, { "monitor", "" }, { "okAction", "page" }, { "onLaunch", "minimize" }, { "autostart", false },
        { "hotkey", true }, { "idleMinutes", 0 },
    // controller
    { "padGlyphs", "auto" }, { "padSwapOk", false }, { "padRumble", true }, {
      "padMaps", new Dictionary<string, object>()
    }, { "padDeadzone", 35 },
    // audio
    { "headsetTool", "" },
    // optional sections
    { "gifts", false }, { "saves", false }, { "wishes", true }, { "crashes", true }, { "music", true }, { "touch", false }, { "voice", false }, { "youtube", false },
        { "browser", "auto" }, { "padWake", false }, { "emus", new object[0] }, { "heroic", false }, { "afterLoads", false },
        { "updates", true }, { "updateSeen", "" }, { "night", 0 }, { "nightFrom", 22 }, { "idleDo", "hide" },
        { "edges", 0 }, { "snow", false }, { "batterySave", true }, { "knob", false }, { "knobButton", "auto" }, { "padAsked", "" }, { "trailerVolume", 25 }, { "bootScreen", true }, { "readyCheck", true }, { "translate", true },
        { "twins", true }, { "versions", true }, { "mods", true }, { "noAsk", true }, { "epicMore", true }, { "calendar", true },
        { "musicFind", true }, { "musicVolume", 25 }, { "thief", true }, { "guard", true }, { "carry", true }, { "asXbox", true },
        { "tubeCorner", true }, { "tubeResume", true },
        { "updateSelf", true }, { "whatsNew", true }, { "lastVersion", "" }, { "textSize", "auto" }, { "backupWeekly", true },
        { "inWindows", true }, { "dnd", false }, { "dndGames", false }, { "helpMenu", true }, { "allSettings", false }
  };
  static string FilePath { get { return Paths.In("settings.json"); } }
  public static void Load() {
    lock (gate) {
      values = J.Load(FilePath) as Dictionary<string, object> ?? new Dictionary<string, object>();
      if (values.ContainsKey("bigText")) {      // the first versions had only a switch
        if (values["bigText"] is bool && (bool)values["bigText"] && !values.ContainsKey("textSize")) values["textSize"] = "115";
        values.Remove("bigText");
      }
      foreach (string k in values.Keys.ToList()) {
        object plain;
        if (!Defaults.TryGetValue(k, out plain)) continue;
        // written by hand as a list: ["gog", "epic"]
        if (plain is string && values[k] is IEnumerable && !(values[k] is string) && !(values[k] is IDictionary))
          values[k] = string.Join(",", J.List(values[k]).Select(Convert.ToString));
        if (!Fits(values[k], plain)) values.Remove(k);
      }
      foreach (string k in new[] { "wallpaper", "headsetTool" }) if (values.ContainsKey(k)) values[k] = J.Way(values, k);
      if (values.ContainsKey("folders")) values["folders"] = J.List(values, "folders").Where(x => J.GoodWay(Convert.ToString(x))).ToArray();
    }
  }
  // A value of a wrong kind, after an edit by hand or from a damaged copy, is the same as no value
  static bool Fits(object v, object plain) {
    if (v == null) return false;
    if (plain is bool) return v is bool;
    if (plain is int) { double d; return !(v is bool) && double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Any,
        CultureInfo.InvariantCulture, out d) && Math.Abs(d) < 1e9; }
    if (plain is string) return !(v is IDictionary);
    return plain is IDictionary ? v is IDictionary : v is IEnumerable && !(v is string) && !(v is IDictionary);
  }
  // Safe mode: whatever is heavy or was chosen by hand and may be broken is not used, but stays written in the file
  public static bool Safe;
  static object Plain(string k) {
    if (EffectKeys.Contains(k) || k == "snow" || k == "music" || k == "musicFind" || k == "sounds") return false;
    return k == "backdrop" ? "game" : k == "wallpaper" || k == "accent" ? "" : k == "theme" ? "graphite" : null;
  }
  public static object Get(string k) {
    if (Safe) { object p = Plain(k); if (p != null) return p; }
    lock (gate) {
      object v; if (values.TryGetValue(k, out v) && v != null) return v; return Defaults.TryGetValue(k, out v) ? v : null;
    }
  }
  public static bool Bool(string k) { object v = Get(k); return v is bool ? (bool)v : v is bool? && ((bool?)v).Value; }
  public static string Str(string k) { return Convert.ToString(Get(k), CultureInfo.InvariantCulture) ?? ""; }
  public static int Int(string k) {
    int n;
    return int.TryParse(Str(k), NumberStyles.Any, CultureInfo.InvariantCulture, out n) ? n
        : Convert.ToInt32(Defaults[k], CultureInfo.InvariantCulture);
  }
  public static List<string> List(string k) {
    return J.List(Get(k)).Select(x => Convert.ToString(x)).Where(x => x != "").ToList();
  }
  public static void Set(string k, object v) {
    lock (gate) { values[k] = v; try { J.Save(FilePath, values); } catch (Exception e) { Log.Error("settings", e); } }
    var c = Changed; if (c != null) c(k);
  }
  // The user has chosen something else than what was there at first
  public static bool Own(string k) {
    lock (gate) {
      object v, plain;
      return values.TryGetValue(k, out v) && v != null && Defaults.TryGetValue(k, out plain)
          && Convert.ToString(v, CultureInfo.InvariantCulture) != Convert.ToString(plain, CultureInfo.InvariantCulture);
    }
  }
  public static void Clear(string k) {
    lock (gate) { values.Remove(k); try { J.Save(FilePath, values); } catch (Exception e) { Log.Error("settings", e); } }
    Tell(k);
  }
  // Names of files: the same on every Windows, also where people use another calendar
  public static string Stamp(DateTime t, string format = "yyyy-MM-dd HH-mm-ss") {
    return t.ToString(format, CultureInfo.InvariantCulture);
  }
  public static void Tell(string k) { var c = Changed; if (c != null) c(k); }
  // Saves without telling anyone: the caller redraws itself
  public static void Quiet(string k, object v) {
    lock (gate) { values[k] = v; try { J.Save(FilePath, values); } catch (Exception e) { Log.Error("settings", e); } }
  }
  public static void Reset() {
    lock (gate) {
      var keep = new[] { "language", "folders", "emus", "demo" }.Where(values.ContainsKey).ToDictionary(k => k, k => values[k]);
      keep["firstRun"] = false;
      values = keep;
      J.Save(FilePath, values);
    }
    var c = Changed; if (c != null) c("*");
  }

  // Performance presets: a preset only flips the switches above, each can be changed afterwards
  public static readonly string[] EffectKeys = { "trailers", "animations", "liveBackdrop", "sharpArt" };
  public static string Preset {
    get {
      int on = EffectKeys.Count(Bool);
      if (on == EffectKeys.Length) return "full"; if (on == 0) return "low";
      return !Bool("trailers") && !Bool("liveBackdrop") && Bool("animations") && Bool("sharpArt") ? "balanced" : "custom";
    }
    set {
      foreach (string k in EffectKeys) Set(k, value == "full" || value == "balanced" && (k == "animations" || k == "sharpArt"));
    }
  }
}

// Every request goes through here: one switch turns the network off completely
static class Net {
  class Client : WebClient {
    protected override WebRequest GetWebRequest(Uri u) {
      var r = base.GetWebRequest(u); r.Timeout = 15000; var h = r as HttpWebRequest;
      if (h != null) {
        h.ReadWriteTimeout = 15000;
        h.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        h.UserAgent = AppInfo.Name + "/" + AppInfo.Version;
      }
      return r;
    }
    // A server may send us on to another address: never to one without protection
    protected override WebResponse GetWebResponse(WebRequest q) {
      var r = base.GetWebResponse(q);
      if (r.ResponseUri == null || r.ResponseUri.Scheme != "https") { r.Close(); throw new WebException("only https"); }
      return r;
    }
  }
  const int Most = 128 << 20;
  // The whole answer, but never more than expected: a wrong server or a trick archive must not eat the memory
  public static byte[] Read(Stream s, long most) {
    var m = new MemoryStream();
    var b = new byte[65536];
    for (int n; (n = s.Read(b, 0, b.Length)) > 0; ) {
      if (m.Length + n > most) throw new InvalidDataException("too big");
      m.Write(b, 0, n);
    }
    return m.ToArray();
  }
  public static bool Off;                      // tests and demo snapshots
  static readonly object gate = new object();
  static readonly Dictionary<string, DateTime> quiet = new Dictionary<string, DateTime>();      // servers that asked to slow down
  static DateTime lost = DateTime.MinValue;      // no connection at all: the next try is a minute later
  public static bool Lost { get { lock (gate) return DateTime.UtcNow < lost; } }
  public static bool Allowed { get { return !Off && Settings.Bool("online") && !Lost; } }
  public static string Get(string url) { return Encoding.UTF8.GetString(Bytes(url)); }
  public static byte[] Bytes(string url) {
    if (!Allowed) throw new WebException("network is off");
    if (!url.StartsWith("https://", StringComparison.Ordinal)) throw new WebException("only https");
    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
    string host = new Uri(url).Host;
    DateTime till;
    lock (gate) if (quiet.TryGetValue(host, out till) && DateTime.UtcNow < till) throw new WebException("waiting for " + host);
    try {
      try { using (var c = new Client()) using (var s = c.OpenRead(url)) return Read(s, Most); }
      catch (IOException e) { throw new WebException(e.Message, e, WebExceptionStatus.ReceiveFailure, null); }
      catch (InvalidDataException e) { throw new WebException(e.Message, e, WebExceptionStatus.MessageLengthLimitExceeded, null); }
    }
    catch (WebException e) {
      var r = e.Response as HttpWebResponse; int code = r == null ? 0 : (int)r.StatusCode;
      // picture servers answer 403 for a file that does not exist
      if (code == 429 || code == 403 && !host.EndsWith(".steamstatic.com")) {
        lock (gate) quiet[host] = DateTime.UtcNow.AddMinutes(10);
        Log.Write(host + " asked to slow down (" + code + "), pausing for 10 minutes");
      }
      if (e.Status == WebExceptionStatus.NameResolutionFailure || e.Status == WebExceptionStatus.ConnectFailure
          || e.Status == WebExceptionStatus.Timeout) {
        lock (gate) lost = DateTime.UtcNow.AddMinutes(1);
        Log.Write("no connection to " + host);
      }
      throw;
    }
  }
  // Text answer kept on disk. An old copy is better than none
  public static string Cached(string url, string name, double days) {
    string f = Path.Combine(Paths.Cache, "web", Paths.Safe(name)), had = null;
    if (File.Exists(f)) had = Read(f);
    if (had != null && (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays < days || !Allowed) return had;
    try {
      string s = Get(url);
      Keep(f, new UTF8Encoding(false).GetBytes(s));
      return s;
    }
    catch (WebException e) { Log.Write("web " + name + ": " + e.Message); return had; }
  }
  // The server asked to slow down
  public static bool Resting(string host) { DateTime till; lock (gate) return quiet.TryGetValue(host, out till) && DateTime.UtcNow < till; }
  // What was kept earlier, however old, without asking the network
  public static string Had(string name) {
    string f = Path.Combine(Paths.Cache, "web", Paths.Safe(name));
    return File.Exists(f) ? Read(f) : null;
  }
  public static void Drop(string name) { try { File.Delete(Path.Combine(Paths.Cache, "web", Paths.Safe(name))); } catch { } }
  static string Read(string f) {
    try { return File.ReadAllText(f, Encoding.UTF8); }
    catch (IOException) { return null; }                        // another thread is just writing it
    catch (UnauthorizedAccessException) { return null; }
  }
  // The whole file or none: a half of an answer would be believed for weeks. A full disk is no reason to show nothing
  static readonly object moving = new object();
  public static bool Keep(string f, byte[] b) {
    string part = f + "." + Thread.CurrentThread.ManagedThreadId + ".tmp";
    try {
      Directory.CreateDirectory(Path.GetDirectoryName(f));
      File.WriteAllBytes(part, b);
      // two threads may bring the same answer at the same moment
      lock (moving) { File.Delete(f); File.Move(part, f); }
      return true;
    } catch (Exception e) {
      Log.Error("cache", e);
      try { File.Delete(part); } catch { }
      return false;
    }
  }
}

static class Sweep {
  // Old answers and pictures from the internet: whatever was not needed for two months is deleted
  public static void Run() {
    string d = Path.Combine(Paths.Cache, "web");
    if (!Directory.Exists(d)) return;
    var old = DateTime.UtcNow.AddDays(-60);
    foreach (var f in new DirectoryInfo(d).GetFiles()) if (f.LastWriteTimeUtc < old) try { f.Delete(); } catch (IOException) { }
  }
}

// Tests and snapshots press every button: with this switch on, nothing outside the launcher is opened or changed
static class Test { public static bool NoDialogs; }

// Pictures live outside of .NET's own memory, so .NET does not hurry to free them. Done when nobody is pressing anything
static class Memory {
  static long last; static int busy;
  static long Now { get { using (var p = System.Diagnostics.Process.GetCurrentProcess()) return p.PrivateMemorySize64; } }
  // hard: a game is running or the launcher is minimized, everything that can be read again is dropped
  public static void Trim(bool hard) {
    if (Ui.Still || !hard && Now < last + (60L << 20) || Interlocked.Exchange(ref busy, 1) == 1) return;
    if (hard) Pictures.Forget();
    Work.Run("memory", () => {
      try {
        if (hard)
          System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); last = Now;
      } finally { busy = 0; }
    });
  }
}

static class Work {
  public static void Run(string name, Action a) {
    ThreadPool.QueueUserWorkItem(_ => { try { a(); } catch (Exception e) { Log.Error(name, e); } });
  }
}
}
