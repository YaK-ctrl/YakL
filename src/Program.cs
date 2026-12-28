// Start of the program, one copy at a time, the global shortcut, snapshots for the README.
//   YakL.exe                    normal start
//   YakL.exe --minimized        start quietly (used by "start with Windows")
//   YakL.exe --data <folder>    keep settings in this folder
//   YakL.exe --play <id>        start this game of the library (shortcuts of single games)
//   YakL.exe --safe             all effects off, drawn without the graphics card (by itself after two failed starts)
//   YakL.exe --uninstall        ask and remove the launcher (from "Installed apps" of Windows)
//   YakL.exe --snap <folder>    draw every page with demo games into PNG files and exit
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: System.Reflection.AssemblyTitle(YakL.AppInfo.Name)]
[assembly: System.Reflection.AssemblyProduct(YakL.AppInfo.Name)]
[assembly: System.Reflection.AssemblyVersion(YakL.AppInfo.Version + ".0")]
[assembly: System.Reflection.AssemblyFileVersion(YakL.AppInfo.Version + ".0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace YakL {

static class Program {
  static string After(string[] a, string key) {
    int k = Array.IndexOf(a, key); return k >= 0 && k + 1 < a.Length ? a[k + 1] : null;
  }
  [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
  [STAThread] static int Main(string[] a) {
    string data = After(a, "--data"), snap = After(a, "--snap");
    if (snap != null && data == null) data = Path.Combine(Path.GetTempPath(), AppInfo.Name + "-snap");
    if (data != null) { Paths.Data = data; Paths.Given = true; }
    string play = After(a, "--play");
    if (snap != null) return Snaps.Run(snap, After(a, "--lang") ?? "en", After(a, "--theme") ?? "graphite");
    // A second start only brings the first window to the front. Every data folder has its own copy
    string id = AppInfo.Name + "-" + Text.Hash(Paths.Data.ToLowerInvariant()).ToString("x8"), remove = After(a, "--remove");
    if (remove != null) return Remover.Run(remove, a.Contains("--wipe"), id);
    if (a.Contains("--uninstall")) return Remover.Ask();
    bool first;
    using (var one = new Mutex(true, @"Local\" + id, out first))
      using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + id + "-show")) {
      if (!first) { if (play != null) Order.Put(play); AllowSetForegroundWindow(-1); show.Set(); return 0; }
      AppDomain.CurrentDomain.UnhandledException += (s, e) => {
        var x = e.ExceptionObject as Exception; if (x != null) { Log.Error("crash", x); Log.Write(x.ToString()); }
        Guard.Fell();
      };
      Settings.Load();
      bool ill = Safe.Begin();
      // The previous version is started only after this copy has let go of its name
      if (Guard.Return(Safe.Bad)) { one.Close(); show.Close(); Guard.Again(); return 0; }
      Work.Run("hidden controllers", AsXbox.Unhide);
      Settings.Safe = ill || a.Contains("--safe");
      L.Use(Settings.Str("language"));
      Library.Load();
      Log.Write(AppInfo.Name + " " + AppInfo.Version + " starts" + (Settings.Safe ? " in safe mode" : ""));
      var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
      if (Settings.Safe) RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
      int faults = 0;
      app.DispatcherUnhandledException += (s, e) => {
        Log.Error("ui", e.Exception); Log.Write(e.Exception.ToString()); if (++faults < 20) e.Handled = true;
      };
      var w = new Win();
      app.MainWindow = w;
      if (a.Contains("--minimized")) w.WindowState = WindowState.Minimized;
      w.Show();
      w.Ready();
      Guard.Begin(600000);
      WhatsNew.Start(w);
      if (Guard.Tell()) w.Toast(L.T("guard.back"));
      else if (ill) w.Toast(L.T("safe.on"));
      else if (!Paths.Writable(Paths.Data)) w.Toast(L.T("start.nowrite", Paths.Data));
      else if (Paths.Fleeting(Paths.Exe)) w.Toast(L.T("start.temp", AppInfo.Name));
      Order.Take();
      if (play != null) w.Later(() => w.PlayId(play));
      var fine = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
      fine.Tick += (s, e) => { fine.Stop(); Safe.End(); };
      fine.Start();
      Autostart.Refresh();
      Work.Run("shortcuts", Links.Refresh);
      Work.Run("installed apps", Installed.Refresh);
      Work.Run("tidy", () => Guard.Tidy(Paths.Exe));
      Work.Run("weekly copy", () => Backup.Weekly(DateTime.Now));
      Work.Run("sweep", Sweep.Run);
      new Thread(() => {
        while (true) { show.WaitOne(); w.Later(() => {
          string id_ = Order.Take();
          if (id_ == Order.Close) { w.Close(); return; }
          w.Wake();
          if (id_ != null) w.PlayId(id_);
        }); }
      }) { IsBackground = true, Name = "second start" }.Start();
      app.Run();
      Safe.End();
      AsXbox.Stop();
      Pads.End();
      if (Updates.Again) { one.Close(); Guard.Again(); }
      return 0;
    }
  }
}

// Counts the starts that did not live for twenty seconds. After two of them in a row the next one is a safe one
static class Safe {
  public static int Bad;      // starts in a row that did not live long enough
  static string Mark { get { return Paths.In("starting.txt"); } }
  public static bool Begin() {
    int n = 0;
    try {
      if (File.Exists(Mark)) int.TryParse(File.ReadAllText(Mark).Trim(), out n);
      Directory.CreateDirectory(Paths.Data);
      File.WriteAllText(Mark, (Math.Max(0, Math.Min(99, n)) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
    } catch (Exception e) { Log.Error("start mark", e); }
    Bad = n;
    return n >= 2;
  }
  public static void End() { try { File.Delete(Mark); } catch (Exception e) { Log.Error("start mark", e); } }
}

// Ctrl+Alt+Home opens the launcher from anywhere
static class HotKey {
  [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, int mod, int vk);
  [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
  static IntPtr hwnd; static bool on;
  public static void Start(Win w, IntPtr h) {
    hwnd = h;
    HwndSource.FromHwnd(h).AddHook((IntPtr x, int msg, IntPtr wp, IntPtr lp, ref bool done) => {
      if (msg == 0x312 && wp.ToInt32() == 1) {
        done = true; if (w.IsActive) w.WindowState = WindowState.Minimized; else w.Wake();
      }
      return IntPtr.Zero;
    });
    Apply();
  }
  public static void Apply() {
    if (hwnd == IntPtr.Zero) return;
    bool want = Settings.Bool("hotkey");
    if (want == on) return;
    if (want) on = RegisterHotKey(hwnd, 1, 1 | 2 | 0x4000, 0x24);
    else { UnregisterHotKey(hwnd, 1); on = false; }
  }
}

// Draws pages without showing a window: for the README and for checking the look
static class Snaps {
  static Win win; static string dir;
  static void Shot(string name) {
    win.Root.Measure(new Size(win.W, Win.H));
    win.Root.Arrange(new Rect(0, 0, win.W, Win.H));
    win.Root.UpdateLayout();
    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke((Action)(() => { }),
        System.Windows.Threading.DispatcherPriority.Loaded);
    win.Root.UpdateLayout();
    var r = new RenderTargetBitmap((int)win.W, (int)Win.H, 96, 96, PixelFormats.Pbgra32);
    r.Render(win.Root);
    var p = new PngBitmapEncoder();
    p.Frames.Add(BitmapFrame.Create(r));
    using (var f = File.Create(Path.Combine(dir, name + ".png"))) p.Save(f);
  }
  public static int Run(string to, string lang, string theme) {
    dir = Path.GetFullPath(to);
    Directory.CreateDirectory(dir);
    Net.Off = true;
    Ui.Still = true;
    Test.NoDialogs = true;
    Settings.Load();
    foreach (var x in new Dictionary<string, object> { { "demo", true }, { "firstRun", false }, { "language", lang },
        { "theme", theme }, { "youtube", true } })
      Settings.Set(x.Key, x.Value);
    L.Use(lang);
    Library.Load();
    new Application();
    win = new Win();
    win.Content = null;
    TextElement.SetFontFamily(win.Root, Ui.Font);
    TextOptions.SetTextFormattingMode(win.Root, TextFormattingMode.Ideal);
    win.SetWidth(1600);
    Shot("home");
    win.Do(Act.Right);
    win.Do(Act.Right);
    Shot("home-2");
    win.GoTab("games");
    Shot("games");
    win.Do(Act.Menu);
    Shot("menu");
    win.ClosePop();
    win.OpenGame(Demo.Games[4]);
    Shot("game");
    win.Do(Act.Back);
    win.GoTab("youtube");
    Shot("youtube");
    win.GoTab("games");
    ((GameGrid)win.TopScreen).Find();
    Shot("search");
    win.ClosePop();
    for (int k = 0; k < Setup.Pages.Length; k++) {
      win.GoTab("home"); win.Push(new Setup(win, k, k == 0 ? 1 : 0)); Shot("settings-" + Setup.Pages[k]);
    }
    var z = new Wizard(win, 0);
    win.GoTab("home");
    win.Push(z);
    for (int k = 0; k < Wizard.Steps.Length; k++) { z.Jump(k); Shot("start-" + (k + 1)); }
    Settings.Set("demo", false);
    win.SetWidth(1600);
    win.GoTab("home");
    Shot("empty");
    Settings.Set("demo", true);
    win.GoTab("home");
    win.SetWidth(2100);
    Shot("wide");
    win.SetWidth(1200);
    Shot("narrow");
    return 0;
  }
}
}
