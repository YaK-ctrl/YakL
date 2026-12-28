// The big picture behind everything, the trailer on top of it, and the queue that reads pictures.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace YakL {

// Two background threads for pictures, so a slow download does not hold the covers back.
// The newest request goes first: it is what the user is looking at now
static class Loader {
  class Job { public Func<bool> Wanted; public Func<BitmapSource> Read; public Action<BitmapSource> Done; }
  static readonly LinkedList<Job> jobs = new LinkedList<Job>();
  static int threads;
  public static Func<bool> Last;      // for the tests: is the newest request still wanted
  // quick: a picture that is still in memory is shown at once, without blinking
  public static void Ask(Dispatcher ui, Func<bool> wanted, Func<BitmapSource> read, Action<BitmapSource> done,
      bool quick = false) {
    if (Ui.Still) { Last = wanted; done(read()); return; }
    if (quick) { var had = Pictures.Peek(read); if (had != null) { done(had); return; } }
    lock (jobs) {
      jobs.AddFirst(new Job {
        Wanted = wanted, Read = read, Done = b => ui.BeginInvoke((Action)(() => { if (wanted()) done(b); }))
      });
      if (jobs.Count > 300) jobs.RemoveLast();
      while (threads < 2) {
        threads++;
        var t = new Thread(Go) { IsBackground = true, Name = "pictures", Priority = ThreadPriority.BelowNormal };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
      }
      Monitor.Pulse(jobs);
    }
  }
  static void Go() {
    while (true) {
      Job j;
      lock (jobs) { while (jobs.Count == 0) Monitor.Wait(jobs); j = jobs.First.Value; jobs.RemoveFirst(); }
      try { if (j.Wanted()) j.Done(j.Read()); } catch (Exception e) { Log.Error("picture job", e); }
    }
  }
}

class Backdrop : Grid {
  readonly Image[] pics = new Image[2];
  int on;
  readonly Border shadeDown, shadeLeft, shadeTop, dim;
  MediaElement video;
  Game game;
  int ask;
  DispatcherTimer wait;
  BitmapSource custom;
  double strength = 1;
  bool paused;
  readonly Snow snow;
  public Backdrop() {
    Background = Theme.Bg; ClipToBounds = true; IsHitTestVisible = false;
    for (int k = 0; k < 2; k++) {
      pics[k] = new Image {
        Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Top,
        HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0, RenderTransformOrigin = new Point(.5, .3),
        RenderTransform = new ScaleTransform(1, 1)
      };
      RenderOptions.SetBitmapScalingMode(pics[k], BitmapScalingMode.Linear);
      Children.Add(pics[k]);
    }
    shadeDown = Shade(new Point(0, 0), new Point(0, 1), 0, 0, .3, 0, .62, 215, .8, 255);
    shadeLeft = Shade(new Point(0, 0), new Point(1, 0), 0, 225, .3, 150, .62, 0, 1, 0);
    shadeTop = Shade(new Point(0, 0), new Point(0, 1), 0, 190, .1, 80, .2, 0, 1, 0);
    dim = new Border { Background = Theme.Bg, Opacity = 0 };
    foreach (var b in new[] { shadeDown, shadeLeft, shadeTop, dim }) Children.Add(b); SizeChanged += (s, e) => Fit();
    if (Settings.Bool("snow")) { snow = new Snow(); SetZIndex(snow, 3); Children.Add(snow); Loaded += (s, e) => snow.Run(!paused); }
    string w = Settings.Str("wallpaper");
    if (Settings.Str("backdrop") == "picture" && File.Exists(w)) {
      custom = Pictures.Load(w, Settings.Bool("sharpArt") ? 1080 : 600);
      if (custom != null) { pics[0].Source = custom; pics[0].Opacity = 1; }
    }
  }
  // Text that scrolls down disappears softly above the button hints
  public static Border Foot(double w) {
    var b = Shade(new Point(0, 0), new Point(0, 1), 0, 0, .45, 250, 1, 255);
    b.Width = w;
    b.Height = 110;
    b.IsHitTestVisible = false;
    return b;
  }
  static Border Shade(Point a, Point b, params double[] stops) {
    var g = new GradientStopCollection();
    var c = Theme.BgColor;
    for (int k = 0; k < stops.Length; k += 2)
      g.Add(new GradientStop(Color.FromArgb((byte)stops[k + 1], c.R, c.G, c.B), stops[k]));
    var l = new LinearGradientBrush(g, a, b);
    l.Freeze();
    return new Border { Background = l };
  }
  // Steam's wide pictures are 3:1. They fill the top part, the rest fades into the background colour
  void Fit() { if (custom != null) return; foreach (var p in pics) p.Height = Math.Max(ActualHeight * .74, ActualWidth * .32); }
  // how strongly the picture is visible: 1 on the home screen, less behind text
  public void Strength(double v) { strength = v; Ui.Move(dim, OpacityProperty, 1 - v, 260); }

  public void Show(Game g) {
    Tint.Follow(Dispatcher, g);
    if (custom != null || Settings.Str("backdrop") == "plain") { game = g; return; }
    if (game != null && g != null && game.Id == g.Id) return;
    game = g;
    int me = ++ask;
    StopVideo();
    if (wait != null) wait.Stop();
    if (g == null || g.IsApp) { Put(null); return; }
    Loader.Ask(Dispatcher, () => me == ask, () => {
      if (!Ui.Still) Thread.Sleep(90); return me == ask ? Pictures.Hero(g) : null;
    }, b => { Put(b); });
    TrailerSoon();
  }
  // New art was downloaded for the shown game
  public void Refresh() { var g = game; if (g == null) return; game = null; Tint.Reset(g.Id); Show(g); }
  void Put(BitmapSource b) {
    if (b != null && pics[on].Source == b && pics[on].Opacity > .5) return;
    int old = on;
    on = 1 - on;
    var p = pics[on];
    Zoom(pics[old], false);
    p.BeginAnimation(OpacityProperty, null);
    p.Opacity = 0;
    p.Source = b;
    SetZIndex(p, 0);
    SetZIndex(pics[old], -1);
    foreach (var s in new[] { shadeDown, shadeLeft, shadeTop, dim }) SetZIndex(s, 2);
    if (b != null) { Ui.Move(p, OpacityProperty, 1, 320); Zoom(p, true); }
    Ui.Move(pics[old], OpacityProperty, 0, 420, () => { if (pics[on] != pics[old]) pics[old].Source = null; });
  }
  static void Zoom(Image p, bool go) {
    var t = (ScaleTransform)p.RenderTransform;
    if (!go || !Ui.Moving || !Settings.Bool("liveBackdrop") || Mains.Save) {
      if (go) {
        t.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        t.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        t.ScaleX = t.ScaleY = 1;
      }
      return;
    }
    var a = new DoubleAnimation(1, 1.07, TimeSpan.FromSeconds(28)) {
      AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
      EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
    };
    Timeline.SetDesiredFrameRate(a, 30);
    t.BeginAnimation(ScaleTransform.ScaleXProperty, a);
    t.BeginAnimation(ScaleTransform.ScaleYProperty, a);
  }

  // ---------- trailer ----------
  void TrailerSoon() {
    if (Ui.Still || !Settings.Bool("trailers") || game == null || game.Store == "demo" || paused || Mains.Save) return;
    int me = ask;
    var g = game;
    if (wait == null) { wait = new DispatcherTimer(); } else wait.Stop();
    wait = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(1, Settings.Int("trailerDelay"))) };
    var t = wait;
    t.Tick += (s, e) => {
      t.Stop();
      if (me != ask || paused) return;
      Work.Run("trailer", () => {
        string f = Trailer.Get(g, () => me == ask && !paused);
        if (f != null) Dispatcher.BeginInvoke((Action)(() => { if (me == ask && !paused) Play(f); }));
      });
    };
    t.Start();
  }
  static bool noVideo;      // Windows N has no media player
  void Play(string f) {
    StopVideo();
    if (noVideo) return;
    var m = new MediaElement {
      LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, IsMuted = Loud == 0, Volume = 0,
      Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Top,
      HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0
    };
    video = m;
    SetZIndex(m, 1);
    // past the age rating and logos
    m.MediaOpened += (s, e) => {
      if (video != m) return;
      if (m.NaturalDuration.HasTimeSpan && m.NaturalDuration.TimeSpan.TotalSeconds > 30) m.Position = TimeSpan.FromSeconds(6);
      Ui.Move(m, OpacityProperty, 1, 700);
      Hear();
      Zoom(pics[on], false);
    };
    m.MediaEnded += (s, e) => { if (video == m) StopVideo(700); };
    m.MediaFailed += (s, e) => {
      Log.Write("trailer does not play: " + (e.ErrorException == null ? "" : e.ErrorException.Message));
      if (video == m) StopVideo();
      if (e.ErrorException is InvalidWmpVersionException) noVideo = true; else Trailer.Bad(f);
    };
    Children.Add(m);
    try { m.Source = new Uri(f); m.Play(); }
    catch (Exception e) { Log.Error("no video on this Windows", e); noVideo = true; video = null; Children.Remove(m); }
  }
  // The sound of the trailer is only on the page of a game, while the launcher is the window in front
  bool page;
  double Loud {
    get {
      var w = Application.Current == null ? null : Application.Current.MainWindow;
      return !page || paused || Ui.Still || Music.Own || w == null || !w.IsActive ? 0
          : Math.Max(0, Math.Min(100, Settings.Int("trailerVolume"))) / 100.0;
    }
  }
  public void Sound(bool on_) {
    page = on_;
    Hear();
    // The trailer was over before the page was opened
    if (on_ && video == null && (wait == null || !wait.IsEnabled)) TrailerSoon();
  }
  public void Hear() {
    var m = video;
    if (m == null) return;
    double v = Loud;
    Music.Hold = v > 0;
    if (v > 0) m.IsMuted = false;
    Ui.Move(m, MediaElement.VolumeProperty, v, 700, () => { if (video == m && Loud == 0) m.IsMuted = true; });
  }
  // Windows sometimes falls over when a picture is taken of a video that is just playing: for this moment it steps aside
  public void Aside(Action take) {
    var m = video;
    int at = m == null ? -1 : Children.IndexOf(m);
    if (at >= 0) Children.RemoveAt(at);
    try { take(); } finally { if (at >= 0) Children.Insert(at, m); }
  }
  void StopVideo(int ms = 180) {
    var m = video;
    video = null;
    Music.Hold = false;
    if (m == null) return;
    Ui.Move(m, MediaElement.VolumeProperty, 0, ms);
    Ui.Move(m, OpacityProperty, 0, ms, () => { m.Stop(); m.Close(); Children.Remove(m); });
  }
  // The launcher is hidden or a game is running: nothing plays, nothing moves
  public void Pause(bool on_) {
    if (paused == on_) return;
    paused = on_;
    if (snow != null) snow.Run(!paused);
    if (paused) {
      if (wait != null) wait.Stop();
      var m = video;
      video = null;
      Music.Hold = false;
      if (m != null) { m.Stop(); m.Close(); Children.Remove(m); }
      foreach (var p in pics) {
        var t = (ScaleTransform)p.RenderTransform;
        t.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        t.BeginAnimation(ScaleTransform.ScaleYProperty, null);
      }
    } else { if (pics[on].Source != null) Zoom(pics[on], true); TrailerSoon(); }
  }
  public void Release() { ask++; Pause(true); }
}
}
