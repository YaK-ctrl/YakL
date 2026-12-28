// Beta: volume and brightness from the controller while a game is running. Hold a button and press the D-pad:
// up and down for the volume, left and right for the brightness of the monitor the game is on.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace YakL {

// Turns "a button is held, a direction is pressed" into steps, with auto-repeat
class KnobReader {
  bool was, stuck; Act last; DateTime from, next;
  public Act Feed(bool held, Act dir, DateTime now) {
    if (!held) { was = false; last = Act.None; return Act.None; }
    // A direction that was pressed before the button belongs to the game
    if (!was) { was = true; from = now; stuck = dir != Act.None; }
    if (dir == Act.None) { stuck = false; last = Act.None; return Act.None; }
    if (stuck) return Act.None;
    if (dir != last) { last = dir; next = now.AddMilliseconds(350); return dir; }
    if (now < next) return Act.None;
    next = now.AddMilliseconds(70);
    return dir;
  }
  // The button alone, held for a moment: time to show the levels
  public bool Rests(DateTime now) { return was && last == Act.None && !stuck && (now - from).TotalMilliseconds > 250; }
}

static class Knob {
  public static readonly string[] Buttons = { "auto", "Select", "R3" };
  public static bool On { get { return Settings.Bool("knob"); } }
  // auto: the microphone button where there is one, games do not use it. Otherwise the small button left of the middle
  public static bool Holds(PadState s, string button, bool mic) {
    if (button == "R3") return (s.B & Btn.R3) != 0;
    if (button == "Select" || !mic) return (s.B & Btn.Select) != 0;
    return (s.B & Btn.Mic) != 0;
  }
  // The D-pad only: a stick moves the hero at the same time
  public static Act Way(Btn b) {
    return (b & Btn.Up) != 0 ? Act.Up : (b & Btn.Down) != 0 ? Act.Down : (b & Btn.Left) != 0 ? Act.Left
        : (b & Btn.Right) != 0 ? Act.Right : Act.None;
  }

  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
  [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
  static bool started;
  static readonly object gate = new object();
  static readonly AutoResetEvent work = new AutoResetEvent(false);
  static int vol, bri;
  public static void Start(Dispatcher ui) {
    if (started || Ui.Still) return;
    started = true;
    new Thread(Watch) { IsBackground = true, Name = "knob pad" }.Start();
    // A monitor needs up to a tenth of a second for an answer: the controller is not kept waiting for it
    new Thread(() => {
      while (true) {
        work.WaitOne();
        int v, b;
        lock (gate) { v = vol; b = bri; vol = bri = 0; }
        try {
          IntPtr m = MonitorFromWindow(GetForegroundWindow(), 1);
          int loud = Audio.Add(v), light = Light.Step(m, b);
          ui.BeginInvoke((Action)(() => KnobBar.Show(m, loud, light)));
        } catch (Exception e) { Log.Error("knob", e); Thread.Sleep(500); }
      }
    }) { IsBackground = true, Name = "knob" }.Start();
  }
  static void Watch() {
    var r = new KnobReader();
    var shown = DateTime.MinValue;
    int me;
    using (var p = System.Diagnostics.Process.GetCurrentProcess()) me = p.Id;
    while (true)
      try {
        var pad = Pads.Current;
        if (!On || pad == null) { r.Feed(false, Act.None, DateTime.UtcNow); Thread.Sleep(500); continue; }
        int who;
        GetWindowThreadProcessId(GetForegroundWindow(), out who);
        // In the launcher the D-pad moves through the menus, and the quick menu has the volume
        if (who == me) { r.Feed(false, Act.None, DateTime.UtcNow); Thread.Sleep(200); continue; }
        var s = Pads.Read();
        string button = Settings.Str("knobButton");
        bool held = Holds(s, button, pad.Mic);
        var now = DateTime.UtcNow;
        Act a = r.Feed(held, held ? Way(s.B) : Act.None, now);
        if (a != Act.None) {
          lock (gate) {
            if (a == Act.Up || a == Act.Down) vol += a == Act.Up ? 2 : -2; else bri += a == Act.Right ? 5 : -5;
          }
          shown = now;
          work.Set();
        }
        // Other buttons have their own work in a game: the levels appear only with the D-pad
        else if (held && pad.Mic && button == "auto" && r.Rests(now) && (now - shown).TotalMilliseconds > 400) {
          shown = now; work.Set();
        }
        Thread.Sleep(held ? 20 : 40);
      } catch (Exception e) { Log.Error("knob pad", e); Thread.Sleep(5000); }
  }
}

// Brightness of the monitor itself, as with its own buttons. -1: this monitor does not allow it
static class Light {
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Physical {
    public IntPtr H; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
  }
  [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
  [DllImport("dxva2.dll", CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n,
      [Out] Physical[] a);
  [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, Physical[] a);
  [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr h, out uint lo, out uint now, out uint hi);
  [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr h, uint v);
  static IntPtr mon;
  static DateTime read;
  static int cur = -1;
  static uint lo, hi;
  static bool own;      // the screen of a laptop: Windows itself changes it
  public static int Percent(uint low, uint now, uint high) {
    return high <= low ? -1 : (int)Math.Round((Math.Max(low, Math.Min(high, now)) - low) * 100.0 / (high - low));
  }
  public static int Step(IntPtr m, int d) {
    if (Ui.Still || m == IntPtr.Zero) return -1;
    bool fresh = m == mon && (DateTime.UtcNow - read).TotalSeconds < (cur < 0 ? 10 : 20);
    if (fresh && (cur < 0 || d == 0)) return cur;
    uint n;
    if (!GetNumberOfPhysicalMonitorsFromHMONITOR(m, out n) || n == 0) return -1;
    var a = new Physical[n];
    if (!GetPhysicalMonitorsFromHMONITOR(m, n, a)) return -1;
    try {
      if (!fresh) {
        mon = m; cur = -1; own = false;
        for (int k = 0; k < 2 && cur < 0; k++) {
          uint c;
          if (GetMonitorBrightness(a[0].H, out lo, out c, out hi)) cur = Percent(lo, c, hi);
          if (cur < 0) Thread.Sleep(50);
        }
        // With a second monitor nobody could tell which of them is meant
        if (cur < 0 && System.Windows.Forms.Screen.AllScreens.Length == 1) { cur = Panel(-1); own = cur >= 0; }
      }
      read = DateTime.UtcNow;
      if (cur < 0 || d == 0) return cur;
      int to = Math.Max(0, Math.Min(100, cur + d));
      if (to == cur) return cur;
      if (own) { if (Panel(to) >= 0) cur = to; }
      else if (SetMonitorBrightness(a[0].H, (uint)Math.Round(lo + to * (hi - (double)lo) / 100))) { cur = to; Thread.Sleep(40); }
      return cur;
    } finally { DestroyPhysicalMonitors(n, a); }
  }
  // Reads the brightness of a built-in screen, or sets it. -1: there is none
  static int Panel(int to) {
    try {
      using (var q = new ManagementObjectSearcher(@"root\wmi", to < 0 ? "SELECT CurrentBrightness FROM WmiMonitorBrightness"
          : "SELECT * FROM WmiMonitorBrightnessMethods"))
        using (var l = q.Get())
          foreach (ManagementObject o in l)
            using (o) {
              if (to < 0) return Convert.ToInt32(o["CurrentBrightness"]);
              o.InvokeMethod("WmiSetBrightness", new object[] { 0u, (byte)to });
              return to;
            }
    } catch (ManagementException) { } catch (COMException) { } catch (UnauthorizedAccessException) { }
    return -1;
  }
}

// Two lines over the game. The window takes neither the focus nor clicks, so the game is not minimized
static class KnobBar {
  [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Box All, Room; public int Flags; }
  [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr m, ref MonitorInfo i);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box r);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int flags);
  [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtrW(IntPtr h, int n);
  [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtrW(IntPtr h, int n, IntPtr v);
  static Window win;
  static IntPtr hwnd;
  static DispatcherTimer timer;
  static readonly Border[] bars = new Border[2];
  static readonly TextBlock[] nums = new TextBlock[2], icons = new TextBlock[2];
  const double Full = 250;
  static Brush Grey(byte a, byte c) { var b = new SolidColorBrush(Color.FromArgb(a, c, c, c)); b.Freeze(); return b; }
  // Always light on dark, whatever the theme is: below it is a game, not the launcher
  public static FrameworkElement Face() {
    var s = new StackPanel { Margin = new Thickness(24, 15, 24, 15) };
    for (int k = 0; k < 2; k++) {
      var r = new DockPanel { Height = 36 };
      icons[k] = Ui.Icon("", 20, Grey(255, 241));
      icons[k].Width = 40;
      nums[k] = new TextBlock {
        FontFamily = Ui.Font, FontSize = 18, Foreground = Grey(255, 241), Width = 62, TextAlignment = TextAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center
      };
      DockPanel.SetDock(nums[k], Dock.Right);
      var g = new Grid { Width = Full, Height = 6, VerticalAlignment = VerticalAlignment.Center };
      g.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Grey(60, 255) });
      bars[k] = new Border {
        CornerRadius = new CornerRadius(3), Background = Grey(255, 241), HorizontalAlignment = HorizontalAlignment.Left
      };
      g.Children.Add(bars[k]);
      r.Children.Add(icons[k]);
      r.Children.Add(nums[k]);
      r.Children.Add(g);
      s.Children.Add(r);
    }
    return new Border {
      CornerRadius = new CornerRadius(18), Background = Grey(232, 20), BorderBrush = Grey(40, 255),
      BorderThickness = new Thickness(1), Child = s
    };
  }
  static void Row(int k, string icon, int v) {
    icons[k].Text = icon;
    nums[k].Text = v < 0 ? "—" : v + "%";
    bars[k].Width = Full * Math.Max(0, Math.Min(100, v)) / 100;
    icons[k].Opacity = nums[k].Opacity = v < 0 ? .45 : 1;
  }
  public static void Levels(int loud, int light) { Row(0, loud > 0 ? "\uE767" : "\uE74F", loud); Row(1, "\uE706", light); }
  public static void Show(IntPtr monitor, int loud, int light) {
    if (win == null) {
      win = new Window {
        Title = AppInfo.Name, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
        Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Focusable = false,
        IsHitTestVisible = false, SizeToContent = SizeToContent.WidthAndHeight, Left = -5000, Top = 0, Content = Face()
      };
      hwnd = new WindowInteropHelper(win).EnsureHandle();
      // not activated, clicks go through, not in Alt+Tab
      SetWindowLongPtrW(hwnd, -20, (IntPtr)((long)GetWindowLongPtrW(hwnd, -20) | 0x08000000 | 0x20 | 0x80));
      timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
      timer.Tick += (s, e) => { timer.Stop(); win.Hide(); };
    }
    Levels(loud, light);
    if (!win.IsVisible) win.Show();
    Put(win, hwnd, monitor);
    timer.Stop();
    timer.Start();
  }
  // In the middle, near the bottom of the monitor.
  // Twice: on a monitor with another scale the window gets another size after the first move
  public static void Put(Window w, IntPtr h, IntPtr monitor) {
    for (int k = 0; k < 2; k++) {
      w.UpdateLayout();
      var i = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
      Box r;
      if (GetMonitorInfoW(monitor, ref i) && GetWindowRect(h, out r))
        SetWindowPos(h, (IntPtr)(-1), (i.All.L + i.All.R - (r.R - r.L)) / 2,
            i.All.B - (r.B - r.T) - (i.All.B - i.All.T) / 12, 0, 0, 0x11);
    }
  }
  [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
  public static IntPtr MonitorOf(IntPtr h) { return MonitorFromWindow(h, 1); }
  // The window covers its whole monitor
  public static bool Whole(IntPtr h) {
    var i = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
    Box r;
    return GetWindowRect(h, out r) && GetMonitorInfoW(MonitorOf(h), ref i) && r.R - r.L >= i.All.R - i.All.L && r.B - r.T >= i.All.B - i.All.T;
  }
}
}
