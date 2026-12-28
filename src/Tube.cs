// BETA. YouTube on the big screen: the installed browser opens in its own window with a separate profile,
// and the controller moves the cursor there. No video is downloaded and the page itself is not changed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace YakL {

static class Tube {
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool GetCursorPos(out Pt p);
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] static extern void mouse_event(int flags, int x, int y, int data, IntPtr extra);
  [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);
  [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
  public const string Home = "https://www.youtube.com/";
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int n);
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr a, IntPtr b);
  static Process proc;
  static Wire wire;                 // null: this window was opened without a connection
  static IntPtr main;               // the window of the browser, not the small one in the corner
  static volatile bool small, busy;
  static DateTime asked;
  public static string More = "";      // for a check: the browser without sound
  public static bool Small { get { return small && Running; } }
  public static bool Tied { get { return wire != null && Running; } }
  static DispatcherTimer timer;
  static Btn was;
  static double fx, fy, wheel;
  static bool armed, pressed;
  static string Profile { get { return Paths.In("browser"); } }

  // Chromium browsers can open a page as an app window. Edge is a part of Windows, so one is always there
  public static List<KeyValuePair<string, string>> Browsers() {
    var r = new List<KeyValuePair<string, string>>();
    foreach (var b in new[] { new[] { "Chrome", "chrome.exe" }, new[] { "Edge", "msedge.exe" }, new[] { "Brave", "brave.exe" },
        new[] { "Vivaldi", "vivaldi.exe" } }) {
      string p = Reg.Get(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + b[1], "").Trim('"');
      if (p != "" && File.Exists(p)) r.Add(new KeyValuePair<string, string>(b[0], p));
    }
    return r;
  }
  public static bool Running { get { try { return proc != null && !proc.HasExited; } catch { return false; } } }
  public static string Args(string profile, string url, int x, int y) {
    return "--app=" + url + " --user-data-dir=\"" + profile + "\" --window-position=" + x + "," + y
        + " --start-fullscreen --no-first-run --no-default-browser-check --disable-features=Translate,CalculateNativeWinOcclusion";
  }
  static IntPtr Main {
    get { if (main == IntPtr.Zero && Running) { proc.Refresh(); main = proc.MainWindowHandle; } return main; }
  }
  // The window is here already: back from the corner or from behind the launcher
  static void Return(Win w, string url) {
    var line = wire;
    small = false;
    w.Cover(true);
    if (line != null) Work.Run("youtube", () => {
      line.Run(Clips.FromCorner);
      if (url != null) line.Run("(()=>{location.href=" + J.Text(url) + ";return 'ok'})()");
    });
    ShowWindow(Main, 9);
    ShowWindow(Main, 3);
    SetForegroundWindow(Main);
  }
  // plain: without a connection. Google does not like to let people sign in through one
  public static string Open(Win w, string url = null, bool plain = false) {
    if (Test.NoDialogs) return null;
    if (Running) { Return(w, url); return null; }
    var l = Browsers();
    if (l.Count == 0) return "tube.nobrowser";
    var b = l.FirstOrDefault(x => x.Key == Settings.Str("browser"));
    if (b.Value == null) b = l[0];
    try {
      var s = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(w).Handle).Bounds;
      Directory.CreateDirectory(Profile);
      string args = Args(Profile, url ?? Home, s.X, s.Y) + More;
      main = IntPtr.Zero;
      small = false;
      wire = !plain && (Settings.Bool("tubeCorner") || Settings.Bool("tubeResume")) ? new Wire() : null;
      proc = wire != null ? wire.Start(b.Value, args) : Process.Start(new ProcessStartInfo(b.Value, args) { UseShellExecute = false });
    } catch (Exception e) { Log.Error("browser", e); wire = null; return "run.failed"; }
    armed = false;
    asked = DateTime.UtcNow.AddSeconds(5);
    w.Cover(true);
    if (timer == null) {
      timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(12) };
      timer.Tick += (o, e) => Tick(w);
    }
    timer.Start();
    return null;
  }
  // Every few seconds: where the video stands, and is it still in the corner
  static void Ask(Win w) {
    if (wire == null || busy || DateTime.UtcNow < asked) return;
    asked = DateTime.UtcNow.AddSeconds(small ? 2 : 5);
    busy = true;
    var line = wire;
    Work.Run("youtube", () => {
      try {
        var c = Clips.Read(line.Run(Clips.Script));
        Clips.Take(c);
        if (c == null || c.Small || !small) return;
        w.Later(() => { small = false; w.TubeChanged(); });      // the small window was closed
      } finally { busy = false; }
    });
  }
  // The browser itself keeps the small window over all others, also over a game
  public static void Corner(Win w) {
    var line = wire;
    if (line == null || small || !Settings.Bool("tubeCorner")) return;
    IntPtr h = Main;
    Work.Run("youtube corner", () => {
      string r = line.Run(Clips.ToCorner, 5000);
      w.Later(() => {
        if (r != "ok") {
          Log.Write("youtube, corner: " + r);
          if (w.IsActive) w.Toast(L.T("tube.novideo")); else OverNote.Show(h, L.T("tube.novideo"), "");
          return;
        }
        small = true;
        asked = DateTime.UtcNow.AddSeconds(3);
        Let();
        ShowWindow(h, 6);
        w.Cover(false);
        w.Wake();
        w.TubeChanged();
      });
    });
  }
  static void Tick(Win w) {
    if (!Running) {
      Let();
      timer.Stop();
      proc = null;
      if (wire != null) wire.Close();
      wire = null;
      bool front = !small && Runner.Now == null;
      small = false;
      w.Cover(false);
      if (front) w.Wake();
      w.TubeChanged();
      return;
    }
    Ask(w);
    int pid;
    IntPtr now_ = GetForegroundWindow();
    GetWindowThreadProcessId(now_, out pid);
    if (small) {
      if (now_ != Main) { Let(); armed = false; return; }
      small = false;      // "back to the page" was pressed in the small window
      w.Cover(true);
      ShowWindow(Main, 3);
    }
    else if (pid == proc.Id && main == IntPtr.Zero) main = now_;
    var s = Pads.Read();
    if (Settings.Bool("padSwapOk")) s.B = Swap(s.B);
    if (pid != proc.Id) { Let(); armed = false; return; }
    if (!armed) { was = s.B; armed = s.B == 0; return; }
    Btn now = s.B & ~was, up = was & ~s.B;
    was = s.B;
    Func<float, double> curve = v => Math.Abs(v) < .15f ? 0 : Math.Sign(v) * Math.Pow((Math.Abs(v) - .15) / .85, 1.8);
    fx += curve(s.LX) * 17;
    fy += curve(s.LY) * 17;
    int dx = (int)fx, dy = (int)fy;
    if (dx != 0 || dy != 0) { fx -= dx; fy -= dy; Pt p; GetCursorPos(out p); SetCursorPos(p.X + dx, p.Y + dy); }
    wheel -= curve(s.RY) * 34;
    int step = (int)wheel;
    if (Math.Abs(step) >= 12) { mouse_event(0x800, 0, 0, step, IntPtr.Zero); wheel -= step; }
    if ((now & Btn.South) != 0) { mouse_event(2, 0, 0, 0, IntPtr.Zero); pressed = true; }
    if ((up & Btn.South) != 0) Let();
    if ((now & Btn.East) != 0) Keys(0x12, 0x25);
    if ((now & Btn.West) != 0) Keys(0x4B);
    if ((now & Btn.North) != 0) Keys(0x46);
    if ((now & Btn.LB) != 0) Keys(0x4A);
    if ((now & Btn.RB) != 0) Keys(0x4C);
    if ((now & Btn.Up) != 0) Keys(0x26);
    if ((now & Btn.Down) != 0) Keys(0x28);
    if ((now & Btn.Left) != 0) Keys(0x25);
    if ((now & Btn.Right) != 0) Keys(0x27);
    if ((now & Btn.Select) != 0) Corner(w);
    if ((now & (Btn.Start | Btn.Guide)) != 0) Close();
  }
  // The mouse button never stays pressed when the window goes away under it
  static void Let() { if (pressed) mouse_event(4, 0, 0, 0, IntPtr.Zero); pressed = false; }
  // The same choice as in the launcher: which of the two buttons confirms
  public static Btn Swap(Btn b) {
    Btn r = b & ~(Btn.South | Btn.East);
    if ((b & Btn.South) != 0) r |= Btn.East;
    if ((b & Btn.East) != 0) r |= Btn.South;
    return r;
  }
  static void Keys(params byte[] vk) {
    foreach (byte k in vk) keybd_event(k, 0, 0, IntPtr.Zero); foreach (byte k in vk.Reverse()) keybd_event(k, 0, 2, IntPtr.Zero);
  }
  public static void Close() { if (Running) PostMessage(Main, 0x10, IntPtr.Zero, IntPtr.Zero); }
  // Removes the separate browser profile with its sign-in
  public static bool Forget() {
    if (Running) return false;
    Clips.Drop();
    try {
      if (Directory.Exists(Profile)) Directory.Delete(Profile, true); return true;
    } catch (Exception e) { Log.Error("browser profile", e); return false; }
  }
}

class TubeScreen : Screen {
  readonly List<Border> pills = new List<Border>();
  readonly List<Action> acts = new List<Action>();
  int sel;
  public TubeScreen(Win w) : base(w) { }
  public override bool Tabs { get { return true; } }
  public override string[] Hints { get { return new[] { "Ok|hint.open", "Settings|hint.quick" }; } }
  public override string Heading { get { return "YouTube"; } }
  public override string Voice { get { return sel < pills.Count ? YakL.Voice.Words(pills[sel]) : ""; } }
  void Pill(string icon, string text, Action a, ref double x, double y) {
    var p = Ui.Pill(icon, text, 22);
    int me = pills.Count;
    pills.Add(p);
    acts.Add(a);
    Ui.Click(p, () => { sel = me; Paint(); a(); }, () => { if (sel != me) { sel = me; Paint(); } });
    p.Measure(new Size(900, 90));
    Children.Add(Ui.At(p, x, y));
    x += p.DesiredSize.Width + 12;
  }
  void Paint() { sel = Math.Max(0, Math.Min(pills.Count - 1, sel)); for (int k = 0; k < pills.Count; k++) Ui.Light(pills[k], k == sel); }
  void Go(string url) { string bad = Tube.Open(Win, url); if (bad != null) Win.Toast(L.T(bad)); }
  public override void Open() {
    Children.Clear();
    pills.Clear();
    acts.Clear();
    Win.Back.Show(null);
    var row = new StackPanel { Orientation = Orientation.Horizontal };
    row.Children.Add(Ui.Say("YouTube", 52, Theme.Ink, true));
    var beta = Ui.Say(L.T("beta"), 16, Theme.OnAccent, true);
    row.Children.Add(new Border {
      Child = beta, Background = Theme.Accent, CornerRadius = new CornerRadius(8), Padding = new Thickness(11, 3, 11, 5),
      Margin = new Thickness(20, 12, 0, 0), VerticalAlignment = VerticalAlignment.Center
    });
    Children.Add(Ui.At(row, Win.Side, 200));
    var t = Ui.Wrap(L.T("tube.text"), 21, Theme.Dim, 860);
    t.Measure(new Size(860, 400));
    Children.Add(Ui.At(t, Win.Side, 284));
    double y = 284 + t.DesiredSize.Height + 30;
    double at = Win.Side;
    var last = Tube.Running ? null : Clips.Last();
    if (last != null) {
      string name = last.Title.Length > 46 ? last.Title.Substring(0, 45).TrimEnd() + "…" : last.Title;
      Pill("\uE768", L.T("tube.resume", name, last.Left), () => Go(Clips.Url(last)), ref at, y);
      Pill("\uE711", L.T("remove"), () => { Clips.Drop(); sel = 0; Open(); }, ref at, y);
      at = Win.Side;
      y += 76;
    }
    Pill(Tube.Running ? "\uE8A7" : "\uE80F", L.T(Tube.Running ? "tube.back" : "tube.open"), () => Go(null), ref at, y);
    if (Tube.Tied && !Tube.Small && Settings.Bool("tubeCorner")) Pill("\uE8A9", L.T("tube.corner"), () => Tube.Corner(Win), ref at, y);
    if (Tube.Running) Pill("\uE711", L.T("tube.k.close"), Tube.Close, ref at, y);
    Paint();
    y += 100;
    bool swap = Settings.Bool("padSwapOk");
    var keys = new[] {
      new[] { "L", "tube.k.cursor" }, new[] { HintBar.Sign(Act.Ok, Pads.Glyphs, swap), "tube.k.click" },
      new[] { HintBar.Sign(Act.Back, Pads.Glyphs, swap), "tube.k.back" }, new[] { HintBar.Sign(Act.Menu, Pads.Glyphs, false),
      "tube.k.pause" }, new[] { HintBar.Sign(Act.Search, Pads.Glyphs, false), "tube.k.full" }, new[] { "R", "tube.k.scroll" },
      new[] { HintBar.Sign(Act.Settings, Pads.Glyphs, false), "tube.k.close" }
    }.Concat(Settings.Bool("tubeCorner") ? new[] { new[] { "⧉", "tube.k.corner" } } : new string[0][]).ToArray();
    double x = Win.Side;
    for (int k = 0; k < keys.Length; k++) {
      var s = new StackPanel { Orientation = Orientation.Horizontal };
      var g = Ui.Say(keys[k][0], 16, Theme.Ink, true);
      g.HorizontalAlignment = HorizontalAlignment.Center;
      g.VerticalAlignment = VerticalAlignment.Center;
      s.Children.Add(new Border {
        Child = g, Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = Theme.Hover
      });
      var n = Ui.Say(L.T(keys[k][1]), 18, Theme.Dim);
      n.VerticalAlignment = VerticalAlignment.Center;
      n.Margin = new Thickness(12, 0, 0, 1);
      s.Children.Add(n);
      Children.Add(Ui.At(s, x + k % 4 * 260, y + k / 4 * 52));
    }
  }
  public override bool Do(Act a) {
    if (a == Act.Ok) { acts[sel](); return true; }
    if (a == Act.Back) { Win.GoTab("home"); return true; }
    if (a == Act.Up && sel == 0) return false;      // to the top menu
    if (a == Act.Left || a == Act.Up) { sel--; Paint(); }
    if (a == Act.Right || a == Act.Down) { sel++; Paint(); }
    return a == Act.Up || a == Act.Down || a == Act.Left || a == Act.Right || a == Act.Menu || a == Act.Search;
  }
}
}
