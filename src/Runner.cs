// Starts a game, notices when it is really running and counts the time.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace YakL {

static class Runner {
  [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int id);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode,
      SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder s, ref int n);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int n);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

  public static Game Now { get; set; }                 // the running game
  public static event Action<Game> Started, Ended;             // raised on a background thread
  public static event Action<Game> Noticed, Left;              // the same for a game started outside the launcher
  public static event Action<Game, DateTime> Died;             // started, but its process has never been seen
  public static DateTime Began;                                // when the last game was seen running
  public static int LastRun;                                   // how many seconds the last game lived
  static int turn;
  static volatile bool waiting;                                // a game was started and is not running yet

  // Only addresses that stores use to start games, and web pages. Never file:, javascript: and so on
  static readonly Regex Safe = new Regex(@"^(steam|com\.epicgames\.launcher|uplay|amazon-games|goggalaxy|origin2?|link2ea|battlenet|riotclient|itch|heroic|playnite|https?)://", Rx.Any);
  public static bool GoodUri(string u) { return Safe.IsMatch(u ?? ""); }

  // With its folder: otherwise a file of the same name beside the launcher would be started
  public static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
  // Returns a text key of the problem, or null when the game is starting
  public static string Start(Game g) {
    if (g.Store == "demo") return "run.demo";
    if (Test.NoDialogs) return null;
    string bad = Go(g);
    if (bad != null) Together.After();
    return bad;
  }
  static string Go(Game g) {
    try {
      if (!g.IsApp) Together.Before(g);
      if (g.Uri.StartsWith("shell:AppsFolder\\", StringComparison.Ordinal))
        Process.Start(new ProcessStartInfo(Explorer, "\"" + g.Uri + "\"") { UseShellExecute = false });
      else if (g.Uri != "" && (GoodUri(g.Uri) || g.Uri.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
          && File.Exists(g.Uri)))
        Process.Start(new ProcessStartInfo(g.Uri) { UseShellExecute = true });
      else {
        string exe = g.Program;
        if (!File.Exists(exe)) return "run.missing";
        string dir = Directory.Exists(g.WorkDir) ? g.WorkDir : Path.GetDirectoryName(exe);
        if (NoAsk.For(g)) NoAsk.Start(exe, g.Options, dir);
        else if (!BattleNetStore.Launch(exe, g.Options))
          Process.Start(new ProcessStartInfo(exe, g.Options) { UseShellExecute = true, WorkingDirectory = dir });
      }
    } catch (Win32Exception e) {
      Log.Error("start " + g.Title, e);
      return e.NativeErrorCode == 1223 ? "run.denied" : e.NativeErrorCode == 1155 ? "run.nostore" : "run.failed";
    }
    catch (Exception e) { Log.Error("start " + g.Title, e); return "run.failed"; }
    Log.Write("start: " + g.Title + " (" + g.Store + ")"); g.Last = Library.Unix(DateTime.UtcNow);
    if (g.IsApp) Library.Count(g, g.Last);
    Library.Keep(g, false);
    if (!g.IsApp && (g.Dir != "" || g.Program != "")) Watch(g, false); return null;
  }

  // This file belongs to the game
  public static bool Of(Game g, string f) {
    return f != "" && (g.Dir != "" ? Folders.Under(f, g.Dir) || Folders.Under(f, Folders.Real(g.Dir)) : g.Program != "" && One(g.Program)(f));
  }
  public static string PathOf(int id) {
    IntPtr h = OpenProcess(0x1000, false, id); if (h == IntPtr.Zero) return "";
    try {
      var s = new StringBuilder(1024); int n = s.Capacity; return QueryFullProcessImageName(h, 0, s, ref n) ? s.ToString() : "";
    } finally { CloseHandle(h); }
  }
  static bool Side(string f) { return Folders.Tool.IsMatch(Path.GetFileName(f)); }
  static List<int> Running(Func<string, bool> fits) {
    var r = new List<int>();
    foreach (var p in Process.GetProcesses())
      using (p) {
        if (p.Id < 8) continue;
        string f = PathOf(p.Id);
        if (f != "" && fits(f)) r.Add(p.Id);
      }
    return r;
  }
  public static bool IsRunning(string exe) {
    return Running(One(exe)).Count > 0;
  }
  static Func<string, bool> One(string exe) {
    string real = Folders.Real(exe);
    return f => string.Equals(f, exe, StringComparison.OrdinalIgnoreCase) || string.Equals(f, real, StringComparison.OrdinalIgnoreCase);
  }
  public static List<int> Inside(string dir) {
    string real = Folders.Real(dir);
    return Running(f => (Folders.Under(f, dir) || Folders.Under(f, real)) && !Side(f));
  }
  // A game has its own folder. When the folder is shared with others, only its own program counts
  static List<int> Alive(Game g) {
    return g.Dir != "" ? Inside(g.Dir) : Running(One(g.Program));
  }
  // The PC slept between two looks with the game open: that is not time in the game
  public static double Awake(double step) { return step > 60 ? 3 : Math.Max(0, step); }
  static void Watch(Game g, bool noticed) {
    int me = Interlocked.Increment(ref turn);
    waiting = true;
    new Thread(() => {
      try {
        // A store may update the game first, so wait for its process for up to ten minutes
        DateTime from = DateTime.Now, until = from.AddMinutes(10);
        bool told = g.Uri != "" || g.Client;
        while (Alive(g).Count == 0) {
          Thread.Sleep(2000);
          if (me != turn || DateTime.Now > until) return;
          if (!told && (DateTime.Now - from).TotalSeconds > 6) {
            told = true; var d = Died; if (d != null) d(g, from.AddSeconds(-2));
          }
        }
        Now = g;
        waiting = false;
        Began = DateTime.Now;
        if (!noticed) Log.Write("running: " + g.Title);
        var s = noticed ? Noticed : Started;
        if (s != null) s(g);
        var clock = Stopwatch.StartNew();
        double awake = 0, was = 0;
        long saved = 0, seen = 0;
        int gone = 0;
        while (gone < 3 && me == turn) {      // three misses in a row: launchers restart the game while it loads
          Thread.Sleep(3000);
          double now = clock.Elapsed.TotalSeconds;
          awake += Awake(now - was);
          was = now;
          gone = Alive(g).Count == 0 ? gone + 1 : 0;
          if (gone == 0) seen = (long)awake;
          if (seen - saved >= 60 || gone >= 3) { Library.AddTime(g.Id, seen - saved); saved = seen; }
        }
        if (me != turn) return;
        LastRun = (int)seen;
        Now = null;
        Log.Write("ended: " + g.Title + ", " + seen / 60 + " min");
        var e = noticed ? Left : Ended;
        if (e != null) e(g);
      } catch (Exception e) { if (me == turn) Now = null; Log.Error("watch", e); }
      finally { if (me == turn) { waiting = false; Together.After(); } }
    }) { IsBackground = true, Name = "game watch" }.Start();
  }
  // The launcher was opened while a game is already running. A program without a window is not a game being played
  public static void Notice() {
    if (Now != null || waiting || Test.NoDialogs) return;
    Work.Run("notice", () => {
      var games = Library.Each.Where(g => g.Dir != "" && g.Store != "demo").ToList(); Game hit = null;
      Func<string, Game, bool> of = (f, g) => Folders.Under(f, g.Dir) || Folders.Under(f, Folders.Real(g.Dir));
      foreach (int id in Running(f => !Side(f) && games.Any(g => of(f, g)))) {
        string f = PathOf(id);
        try { using (var p = Process.GetProcessById(id)) if (p.MainWindowHandle == IntPtr.Zero) continue; } catch { continue; }
        hit = games.FirstOrDefault(g => of(f, g));
        if (hit != null) break;
      }
      if (hit == null || Now != null || waiting) return;
      Log.Write("already running: " + hit.Title);
      Watch(hit, true);
    });
  }
  static IntPtr WindowOf(Game g) {
    foreach (int id in Alive(g))
      try {
        using (var p = Process.GetProcessById(id)) if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle;
      } catch { }
    return IntPtr.Zero;
  }
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int id);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  // 0: still nothing, 1: the game has a window, 2: a strange window is in front, the player must see it. Stores do not count
  public static int Look(Game g) {
    if ((g.Dir != "" || g.Program != "") && WindowOf(g) != IntPtr.Zero) return 1;
    IntPtr h = GetForegroundWindow();
    if (h == IntPtr.Zero) return 0;
    int id;
    GetWindowThreadProcessId(h, out id);
    using (var me = Process.GetCurrentProcess()) if (id == me.Id) return 0;
    var s = new StringBuilder(64);
    GetClassName(h, s, 64);
    if (Regex.IsMatch(s.ToString(), "^(Progman|WorkerW|Shell_.*|ForegroundStaging|XamlExplorerHost.*|Windows\\.UI\\.Core.*)$")) return 0;
    return Regex.IsMatch(Path.GetFileName(PathOf(id)), @"^(steam.*|epic.*|galaxy.*|gog.*|explorer|ea.*|upc|ubisoft.*|battle\.net|riot.*|launcher|)(\.exe)?$",
        Rx.Any) ? 0 : 2;
  }
  public static bool Show(Game g) {
    IntPtr h = WindowOf(g); if (h == IntPtr.Zero) return false; if (IsIconic(h)) ShowWindow(h, 9); return SetForegroundWindow(h);
  }
  // Asks politely, like the X button: the game can save. Nothing is killed
  public static bool Close(Game g) {
    bool any = false;
    foreach (int id in Alive(g)) try { using (var p = Process.GetProcessById(id)) any |= p.CloseMainWindow(); } catch { }
    return any;
  }
  public static void OpenFolder(Game g) { Explore(g.Dir); }
  public static void Explore(string dir) {
    if (Test.NoDialogs) return;
    try {
      if (Directory.Exists(dir))
        Process.Start(new ProcessStartInfo(Explorer, "\"" + dir + "\"") { UseShellExecute = false });
    } catch (Exception e) { Log.Error("folder", e); }
  }
  // A page inside the store program: downloads, uninstall. The store itself asks for confirmation
  public static void Store(string uri) {
    if (Test.NoDialogs || !GoodUri(uri)) return;
    try {
      Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
    } catch (Exception e) { Log.Error("store page", e); }
  }
  // The list of installed programs in the settings of Windows
  public static void Programs() {
    if (Test.NoDialogs) return;
    try { Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true }); }
    catch (Exception e) { Log.Error("programs", e); }
  }
  public static void Web(string url) {
    if (Test.NoDialogs) return;
    try {
      if (Regex.IsMatch(url, "^https://", Rx.Any))
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    } catch (Exception e) { Log.Error("web", e); }
  }
}
}
