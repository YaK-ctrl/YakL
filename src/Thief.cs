// Which program has pushed the game to the background. Windows itself tells when another window comes to the front,
// so nothing is asked again and again. Only while a game is running.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace YakL {

static class Thief {
  delegate void Hook(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
  [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr mod, Hook p, uint pid, uint thread, uint flags);
  [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
  [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int id);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  public class Case { public string Name = "", File = ""; public long At; public int Times; }
  static readonly Dictionary<string, Case> cases = new Dictionary<string, Case>();      // since the launcher was opened
  static Hook hook;
  static IntPtr on, game;
  static bool whole;
  static Dispatcher ui;

  // Both are called on the thread of the window
  public static void Start(Dispatcher d) {
    if (on != IntPtr.Zero || !Settings.Bool("thief") || Test.NoDialogs) return;
    ui = d;
    hook = (a, b, h, c, e, f, g) => { try { See(h); } catch (Exception x) { Log.Error("who minimised", x); } };
    on = SetWinEventHook(3, 3, IntPtr.Zero, hook, 0, 0, 0);
    See(GetForegroundWindow());
  }
  public static void Stop() { if (on != IntPtr.Zero) UnhookWinEvent(on); on = game = IntPtr.Zero; }

  // Alt+Tab, the Windows key, the taskbar and a click beside the game are the player himself
  static readonly Regex Shell = new Regex(@"^(Shell_TrayWnd|Shell_SecondaryTrayWnd|XamlExplorerHostIslandWindow|MultitaskingViewFrame|ForegroundStaging|TaskSwitcherWnd|TaskSwitcherOverlayWnd|Progman|WorkerW|Windows\.UI\.Core\.CoreWindow)$");
  public static bool Guilty(bool ours, string kind, bool keys, bool fullscreen, bool click) {
    return !ours && !keys && (fullscreen || !click) && !Shell.IsMatch(kind ?? "");
  }
  static bool Down(int k) { return (GetAsyncKeyState(k) & 0x8001) != 0; }
  static void See(IntPtr h) {
    var g = Runner.Now;
    if (g == null || h == IntPtr.Zero) return;
    int id;
    GetWindowThreadProcessId(h, out id);
    string f = Runner.PathOf(id);
    bool keys = Down(0x12) | Down(0x5B) | Down(0x5C) | Down(0x1B) & Down(0x11), click = Down(1);
    if (Runner.Of(g, f)) { game = h; whole = KnobBar.Whole(h); return; }
    if (game == IntPtr.Zero) return;
    IntPtr was = game;
    game = IntPtr.Zero;
    var s = new StringBuilder(128);
    GetClassName(h, s, 128);
    int me;
    using (var p = Process.GetCurrentProcess()) me = p.Id;
    if (!Guilty(id == me, s.ToString(), keys, whole || IsIconic(was), click)) return;
    var t = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(2.5) };
    t.Tick += (o, e) => {
      t.Stop();
      if (!IsWindow(was) || Runner.Now == null || Runner.Now.Id != g.Id) return;      // the game is over: nobody is to blame
      int now;
      GetWindowThreadProcessId(GetForegroundWindow(), out now);
      if (Runner.Of(g, Runner.PathOf(now))) return;                                   // it was in front for a moment only
      var c = Tell(g, NameOf(f), f);
      if (!Dnd.On) OverNote.Show(was, L.T("thief.title", c.Name), L.T("thief.back"));
    };
    t.Start();
  }
  public static string NameOf(string f) {
    if (string.IsNullOrEmpty(f)) return "Windows";
    try { string n = FileVersionInfo.GetVersionInfo(f).FileDescription; if (!string.IsNullOrWhiteSpace(n)) return n.Trim(); } catch (IOException) { }
    return Path.GetFileNameWithoutExtension(f);
  }
  public static Case Tell(Game g, string name, string file) {
    lock (cases) {
      Case c;
      if (!cases.TryGetValue(g.Id, out c) || c.Name != name) cases[g.Id] = c = new Case { Name = name, File = file };
      c.Times++;
      c.At = Library.Unix(DateTime.UtcNow);
      Log.Write("the game " + g.Title + " was pushed back by " + name + " (" + file + ")");
      return c;
    }
  }
  public static Case Of(Game g) { lock (cases) { Case c; return Settings.Bool("thief") && cases.TryGetValue(g.Id, out c) ? c : null; } }
  public static void Forget(Game g) { lock (cases) cases.Remove(g.Id); }
  public static Entry Row(Win w, Game g) {
    var c = Of(g);
    if (c == null) return null;
    return new Entry {
      Icon = "\uE7BA", Text = L.T("thief.who"), Value = () => c.Name, Do = () => {
        var p = Popup.Menu(L.T("thief.who"), new[] {
          new Entry { Text = L.T("thief.forget"), Do = () => Forget(g) }, new Entry { Text = L.T("close"), Do = () => { } }
        });
        p.Text = L.T("thief.text", c.Name, c.Times, L.Ago(c.At)) + (c.File == "" ? "" : "\n" + c.File);
        w.Show(p);
      }
    };
  }
}

// A few words over a game or another window. Takes no focus and no clicks, goes away by itself
static class OverNote {
  [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtrW(IntPtr h, int n);
  [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtrW(IntPtr h, int n, IntPtr v);
  static Window win;
  static DispatcherTimer timer;
  static Brush Grey(byte a, byte c) { var b = new SolidColorBrush(Color.FromArgb(a, c, c, c)); b.Freeze(); return b; }
  // Always light on dark, whatever the theme is
  public static FrameworkElement Face(string title, string text) {
    var s = new StackPanel { Margin = new Thickness(26, 16, 28, 18) };
    foreach (string x in new[] { title, text }.Where(x => x != "")) {
      var t = new TextBlock {
        Text = x, FontFamily = Ui.Font, FontSize = s.Children.Count == 0 ? 18 : 15, Foreground = Grey(255, (byte)(s.Children.Count == 0 ? 241 : 178)),
        MaxWidth = 460, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, s.Children.Count == 0 ? 0 : 5, 0, 0)
      };
      s.Children.Add(t);
    }
    return new Border {
      CornerRadius = new CornerRadius(18), Background = Grey(236, 20), BorderBrush = Grey(40, 255),
      BorderThickness = new Thickness(1), Child = s
    };
  }
  public static void Show(IntPtr near, string title, string text) {
    if (Test.NoDialogs) return;
    if (timer != null) timer.Stop();
    if (win != null) win.Close();
    var w = win = new Window {
      Title = AppInfo.Name, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
      Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Focusable = false,
      IsHitTestVisible = false, SizeToContent = SizeToContent.WidthAndHeight, Left = -5000, Top = 0, Content = Face(title, text)
    };
    IntPtr h = new WindowInteropHelper(w).EnsureHandle();
    SetWindowLongPtrW(h, -20, (IntPtr)((long)GetWindowLongPtrW(h, -20) | 0x08000000 | 0x20 | 0x80));
    w.Show();
    KnobBar.Put(w, h, KnobBar.MonitorOf(near));
    timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
    var mine = timer;
    mine.Tick += (o, e) => { mine.Stop(); if (win == w) win = null; w.Close(); };
    mine.Start();
  }
}
}
