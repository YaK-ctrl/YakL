// The main window: layers, tabs, input. What is inside is drawn by screens (Home, GameGrid, GamePage, Setup...).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace YakL {

// One full-window page. The height is always 900 units, the width follows the monitor (Win.W)
abstract class Screen : Canvas {
  protected readonly Win Win; protected Screen(Win w) { Win = w; }
  public virtual void Open() { }                       // shown, or shown again
  public virtual void Leave() { }
  public abstract bool Do(Act a);                      // false: not mine
  public virtual string[] Hints { get { return new string[0]; } }      // "Ok|text key"
  public virtual void Wheel(int d) { Do(d > 0 ? Act.Up : Act.Down); }
  // How far a finger goes for one step: sideways (Left and Right) and up or down (the wheel). 0: not at all
  public virtual Size Pull { get { return new Size(0, 70); } }
  public virtual void Fresh() { }                      // the game list changed
  public virtual bool Tabs { get { return false; } }   // shows the top menu
  public virtual void Dull(bool on) { }                // the top menu is chosen now, not the page
  public virtual IEnumerable<FrameworkElement> Tiles { get { return new FrameworkElement[0]; } }      // they come one after another
  // Lies under a page: a click beside everything closes the page. The end of a double click that opened it does not
  protected UIElement Outside() {
    bool down = false;
    var b = new Border { Width = 6000, Height = 4000, Background = Brushes.Transparent };
    b.MouseLeftButtonDown += (s, e) => down = e.ClickCount == 1;
    b.MouseLeftButtonUp += (s, e) => { if (!down) return; down = false; e.Handled = true; Win.Back_(); };
    return Ui.At(b, -2000, -1500);
  }
  public virtual string Heading { get { return ""; } }      // for a screen reader: the page, and what is chosen in it
  public virtual string Voice { get { return ""; } }
}

class Win : Window {
  public double W = 1600; public const double H = 900, Side = 72;
  public readonly Grid Root = new Grid();
  readonly Canvas ui = new Canvas { Height = H }, host = new Canvas(), over = new Canvas();
  readonly Viewbox box;
  public Backdrop Back;
  readonly List<Screen> stack = new List<Screen>();
  public Popup Pop;
  TopBar top;
  HintBar hints;
  Border toast;
  DispatcherTimer toastTimer, padTimer, slow;
  Border night;
  Saver saver;
  Action toastDo;
  readonly PadReader reader = new PadReader();
  readonly Carry carry;
  public bool PadMode;
  DateTime used = DateTime.UtcNow;
  IntPtr hwnd;
  public bool Quitting;
  public string Tab = "home"; double lastAspect;

  public Win() {
    carry = new Carry(this);
    Title = AppInfo.Name;
    Background = Brushes.Black;
    FontFamily = Ui.Font;
    UseLayoutRounding = true;
    AllowDrop = true;
    Width = 1280;
    Height = 720;
    MinWidth = 720;
    MinHeight = 420;
    WindowStartupLocation = Settings.Bool("fullscreen") ? WindowStartupLocation.CenterScreen : WindowStartupLocation.Manual;
    Content = Root;
    try {
      Icon = System.Windows.Media.Imaging.BitmapFrame.Create(System.Reflection.Assembly.GetExecutingAssembly()
          .GetManifestResourceStream("app.ico"));
    } catch { }
    RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
    box = new Viewbox { Child = ui, Stretch = Stretch.Uniform };
    Root.SizeChanged += (s, e) => Shape(e.NewSize);
    KeyDown += OnKey;
    PreviewKeyDown += (s, e) => { if (Echo()) e.Handled = true; };
    PreviewMouseDown += (s, e) => {
      if (Echo()) e.Handled = true;
      else if (e.ChangedButton == MouseButton.Left) { Press(e.GetPosition(ui)); carry.Down(e.GetPosition(ui).Y); }
    };
    PreviewMouseUp += (s, e) => { if (Echo() | (e.ChangedButton == MouseButton.Left && carry.Up()) | (e.ChangedButton == MouseButton.Left && finger.Up())) e.Handled = true; };
    MouseWheel += (s, e) => {
      if (Awake()) return;
      Touch(false);
      int n = Notches(e.Delta);
      for (int k = Math.Min(6, Math.Abs(n)); k > 0; k--)
        if (Pop != null) Pop.Do(n > 0 ? Act.Up : Act.Down);
        else if (Top != null) Top.Wheel(Math.Sign(n));
    };
    LostMouseCapture += (s, e) => { if (carry.On) carry.Up(); };
    PreviewMouseMove += (s, e) => {
      if (carry.Move(e.LeftButton == MouseButtonState.Pressed)) { finger.Up(); return; }
      if (MouseMoved(e) && !Echo()) { Touch(false); if (OnTop) top.Leave(); }
      if (e.LeftButton == MouseButtonState.Pressed) Drag(e.GetPosition(ui)); else finger.Up();
    };
    MouseRightButtonUp += (s, e) => { if (Pop != null) ClosePop(); else Do(Act.Menu); };
    MouseUp += (s, e) => { if (e.ChangedButton == MouseButton.XButton1 && !Awake()) { e.Handled = true; Do(Act.Back); } };
    Drop += OnDrop;
    StateChanged += (s, e) => { if (placed && WindowState != WindowState.Minimized) big = WindowState == WindowState.Maximized; Calm(); };
    IsVisibleChanged += (s, e) => Calm();
    Activated += (s, e) => { Music.Front = true; reader.Armed = false; Calm(); Voice.Forget(); Voice.Soon(this); };
    Deactivated += (s, e) => { Music.Front = false; Calm(); };
    padTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
    padTimer.Tick += (s, e) => PadTick();
    slow = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
    slow.Tick += (s, e) => Slow();
    Settings.Changed += k => Later(() => SettingChanged(k));
    Library.Changed += () => Later(Fresh);
    Rebuild();
  }
  public void Later(Action a) { Dispatcher.BeginInvoke(a); }
  new Screen Top { get { return stack.Count == 0 ? null : stack[stack.Count - 1]; } }
  public Screen TopScreen { get { return Top; } }
  public void TubeChanged() { if (Top is TubeScreen) Top.Open(); }

  // ---------- building ----------
  // Theme, language or tile size changed: everything is drawn again, the same page stays open
  public void Rebuild() {
    Theme.Apply();
    int wiz = Top is Wizard ? ((Wizard)Top).Step : 0, wizSel = Top is Wizard ? ((Wizard)Top).Sel : -2;
    bool setup = Top is Setup;
    int tab = setup ? ((Setup)Top).Page : 0, row = setup ? ((Setup)Top).Row : 0;
    string sought = setup ? ((Setup)Top).Sought : "";
    Ui.AskWindows();
    if (Back != null) Back.Release();
    foreach (var s in stack) s.Leave();
    stack.Clear();
    Pop = null;
    saver = null;
    if (Booting) boot.Drop();
    Root.Children.Clear();
    ui.Children.Clear();
    host.Children.Clear();
    over.Children.Clear();
    Root.Background = Theme.Bg;
    Back = new Backdrop();
    Root.Children.Add(Back);
    Root.Children.Add(box);
    night = new Border { Background = Brushes.Black, IsHitTestVisible = false };
    Root.Children.Add(night);
    Dusk();
    top = new TopBar(this);
    hints = new HintBar(this);
    toast = null;
    ui.Children.Add(host);
    ui.Children.Add(top);
    ui.Children.Add(hints);
    ui.Children.Add(over);
    Back.Pause(Hush);
    Canvas.SetLeft(hints, Side);
    Canvas.SetTop(hints, 846);
    if (Settings.Bool("firstRun")) { Push(new Wizard(this, wiz, wizSel)); return; }
    GoTab(Tab == "youtube" ? "home" : Tab);
    if (setup) Push(new Setup(this, tab, row, sought));
  }
  // Some TVs cut off the edges of the picture: everything except the background moves a little inside
  void Edges() {
    double e = Math.Max(0, Math.Min(8, Settings.Int("edges"))) / 100.0, x = Root.ActualWidth * e, y = Root.ActualHeight * e;
    box.Margin = new Thickness(x, y, x, y);
  }
  // Wide and narrow monitors: more or fewer tiles fit, nothing is stretched
  void Shape(Size s) {
    if (s.Height < 10) return;
    Edges();
    double w = Math.Round(Math.Max(1180, Math.Min(2700, H * s.Width / s.Height)));
    if (Math.Abs(w - lastAspect) < 2) return;
    lastAspect = w;
    W = w;
    ui.Width = w;
    Rebuild();
  }
  public void SetWidth(double w) { lastAspect = W = w; ui.Width = w; Rebuild(); }
  void SettingChanged(string k) {
    if (k == "language") L.Use(Settings.Str("language"));
    if (new[] { "*", "theme", "accent", "language", "tile", "backdrop", "wallpaper", "showStoreBadge", "showNames", "textSize", "clock24",
        "gifts", "youtube", "demo", "showHints", "sharpArt", "snow" }.Contains(k)) {
      if (k == "sharpArt") Pictures.Forget(); if (k == "*") L.Use(Settings.Str("language")); Rebuild();
    }
    if (k == "trailers" || k == "liveBackdrop" || k == "animations") { Back.Pause(true); Calm(); }
    if (k == "fullscreen" || k == "monitor" || k == "*") Place();
    if (k == "folders" || k == "stores_off" || k == "online" || k == "emus" || k == "heroic") Rescan(false);
    if (k == "night" || k == "nightFrom") Dusk();
    if (k == "translate") Online.Forget();
    if (k == "edges" || k == "*") Edges();
    if (k == "twins") Fresh();
    if (k == "music" || k == "musicFind") Music.Stop();
    if (k == "thief" && !Settings.Bool(k)) Thief.Stop();
    if (k == "asXbox" && !Settings.Bool(k)) Work.Run("as xbox", AsXbox.Stop);
    if (k == "afterLoads" && !Settings.Bool(k)) AfterLoads.Set(this, "");
    if (k == "emus" && Top is Setup) Top.Fresh();
    if (k == "padGlyphs" || k == "padSwapOk") hints.Draw();
    if (k == "hotkey") HotKey.Apply();
    if (k == "dnd" || k == "*") top.Draw();
    if (k == "inWindows" || k == "*") Work.Run("installed apps", Installed.Refresh);
  }

  // ---------- moving between pages ----------
  public void GoTab(string id) {
    int way = Math.Sign(Array.IndexOf(TabIds, id) - Array.IndexOf(TabIds, Tab));
    Tab = id;
    while (stack.Count > 0) Remove(Top);
    Screen s = id == "games" ? new GameGrid(this, false) : id == "apps" ? Library.Apps.Count == 0 ? (Screen)Picker.ProgramsPage(this, true) : new GameGrid(this, true) : id == "youtube"
        ? (Screen)new TubeScreen(this) : new Home(this);
    Add(s, 0);
    top.Draw();
    Ui.Wave(s.Tiles, way);
  }
  void Add(Screen s, double from) {
    top.Leave();
    stack.Add(s);
    host.Children.Add(s);
    if (!Ui.Still) {
      s.Opacity = 0;
      Ui.Move(s, OpacityProperty, 1, 200);
      if (from != 0) {
        var t = new TranslateTransform(0, from); s.RenderTransform = t; Ui.Move(t, TranslateTransform.YProperty, 0, 260);
      }
    }
    top.Visibility = s.Tabs ? Visibility.Visible : Visibility.Hidden;
    s.Open();
    hints.Draw();
  }
  void Remove(Screen s) { s.Leave(); stack.Remove(s); host.Children.Remove(s); }
  public void Push(Screen s) { if (Top != null) { Top.Leave(); Top.Visibility = Visibility.Hidden; } Add(s, 24); }
  public void Back_() {
    if (stack.Count < 2) return;
    Remove(Top);
    Top.Visibility = Visibility.Visible;
    top.Visibility = Top.Tabs ? Visibility.Visible : Visibility.Hidden;
    Top.Open();
    hints.Draw();
  }
  // Another folder in the list of folders: "back" still leaves the list at once
  public void Swap(ListPage p) { if (Top is ListPage) Remove(Top); Add(p, 0); }
  // From the quick menu: one list never lies on top of another
  public void Open(ListPage p) { if (Top is Wizard) return; if (Top is ListPage) Back_(); Push(p); }
  public void OpenGame(Game g) { Push(new GamePage(this, g)); }
  void Fresh() { if (Top != null) Top.Fresh(); top.Draw(); hints.Draw(); }
  public string[] TabIds {
    get {
      return new[] { "home", "games", "apps" }.Concat(Settings.Bool("youtube") ? new[] { "youtube" } : new string[0]).ToArray();
    }
  }

  // ---------- input ----------
  // Touchpads send a turn of the wheel in many small parts
  static int turned;
  public static int Notches(int delta) {
    if (Math.Sign(delta) != Math.Sign(turned)) turned = 0;
    turned += delta;
    int n = turned / 120;
    turned -= n * 120;
    return n;
  }
  public bool OnTop { get { return top != null && top.On; } }
  public string TopVoice { get { return top.Voice; } }
  static Point lastMouse = new Point(-1, -1);
  // WPF repeats "mouse moved" when things slide under a resting cursor. Only a real move counts
  public static bool MouseMoved(MouseEventArgs e) {
    var w = Application.Current == null ? null : Application.Current.MainWindow;
    if (w == null) return false;
    Point p = e.GetPosition(w);
    if (e.RoutedEvent == PreviewMouseMoveEvent) {
      bool moved = lastMouse.X >= 0 && (Math.Abs(p.X - lastMouse.X) > 1 || Math.Abs(p.Y - lastMouse.Y) > 1);
      lastMouse = p;
      realMove = moved;
    }
    return realMove && !(finger.Pulled && Settings.Bool("touch"));
  }
  static bool realMove;
  static readonly Swipe finger = new Swipe();
  // In a text field the mouse selects text
  public void Press(Point p) { if (Pop == null || !Pop.Typing) finger.Down(p); }
  public bool Release() { return finger.Up(); }
  public void Drag(Point p) {
    bool on = Settings.Bool("touch") && Top != null, sideways;
    Size far = !on ? new Size(0, 0) : Pop != null ? new Size(0, 60) : Top.Pull;
    int n = finger.Move(p, far.Width, far.Height, out sideways);
    try {
      for (int k = Math.Min(8, Math.Abs(n)); k > 0; k--)
        if (Pop != null) Pop.Do(n > 0 ? Act.Up : Act.Down);
        else if (sideways) Top.Do(n > 0 ? Act.Left : Act.Right);
        else Top.Wheel(Math.Sign(n));
    } catch (Exception e) { Log.Error("action finger", e); }
  }
  // The first press only takes the clock away
  public bool Resting { get { return saver != null; } }
  public bool Awake() {
    used = DateTime.UtcNow;
    if (saver == null) return false;
    Root.Children.Remove(saver);
    saver = null;
    Calm();
    return true;
  }
  public void Rest_() {
    if (saver != null) return;
    saver = new Saver();
    saver.MouseLeftButtonUp += (s, e) => { e.Handled = true; Awake(); };
    Root.Children.Add(saver);
    Calm();
  }
  void Touch(bool pad) {
    Awake();

    if (pad != PadMode) { PadMode = pad; hints.Draw(); }
    var c = pad ? Cursors.None : null;
    if (Cursor != c) Cursor = c;
  }
  static readonly Dictionary<Key, Act> keys = new Dictionary<Key, Act> {
    { Key.Left, Act.Left }, { Key.Right, Act.Right }, { Key.Up, Act.Up }, { Key.Down, Act.Down }, { Key.Enter, Act.Ok },
    { Key.Space, Act.Ok }, { Key.Escape, Act.Back }, { Key.Back, Act.Back }, { Key.M, Act.Menu }, { Key.Apps, Act.Menu },
    { Key.F, Act.Search }, { Key.Q, Act.PrevTab }, { Key.E, Act.NextTab }, { Key.PageUp, Act.PageUp },
    { Key.PageDown, Act.PageDown }, { Key.F10, Act.Settings }, { Key.BrowserBack, Act.Back }
  };
  void OnKey(object s, KeyEventArgs e) {
    var k = e.Key == Key.System ? e.SystemKey : e.Key;
    if (Awake()) { e.Handled = true; return; }
    if (Pop != null && Pop.Typing && k != Key.Escape && k != Key.Enter && k != Key.Up && k != Key.Down
        && k != Key.F11 && k != Key.F12) return;
    Touch(false);
    if (k == Key.F1) {
      e.Handled = true; if (!(Top is Setup) && !(Top is Wizard)) { ClosePop(); Push(new Setup(this, 0, 0)); } return;
    }
    if (k == Key.F11) { e.Handled = true; Settings.Set("fullscreen", !Settings.Bool("fullscreen")); return; }
    if (k == Key.F12) { e.Handled = true; Picture(); return; }
    if (k == Key.F5) { e.Handled = true; Rescan(true); return; }
    Act a; if (keys.TryGetValue(k, out a) && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; Do(a); }
  }
  static float Dead { get { return Math.Max(10, Math.Min(90, Settings.Int("padDeadzone"))) / 100f; } }
  bool Echo() { return !Ui.Still && Pads.List.Count > 0 && reader.Echo(Pads.Read(), DateTime.UtcNow, Dead); }
  void PadTick() {
    int pace = Pads.List.Count == 0 ? 250 : 16;
    if (padTimer.Interval.TotalMilliseconds != pace) padTimer.Interval = TimeSpan.FromMilliseconds(pace);
    if (!IsActive || !IsVisible || Pads.List.Count == 0) return;
    var s = Pads.Read();
    foreach (var a in reader.Feed(s, DateTime.UtcNow, Settings.Bool("padSwapOk"), Dead)) {
      bool slept = Awake();
      Touch(true);
      if (!slept) Do(a);
    }
    if (Top is Setup) ((Setup)Top).PadLive(s);
    if (Top is Wizard) ((Wizard)Top).PadLive(s);
    if (Pop != null) Pop.PadLive();
  }
  public void Do(Act a) { Do_(a); Voice.Soon(this); }
  void Do_(Act a) {
    try {
      if (Booting) { if (a == Act.Back) { boot.Hide(); Calm(); } return; }
      if (Pop != null) { Audio.Click(a == Act.Ok ? "ok" : a == Act.Back ? "back" : "move"); Pop.Do(a); return; }
      if (toastDo != null && a == Act.Menu) { var d = toastDo; HideToast(); d(); return; }
      if (Top == null) return;
      if (a == Act.Ok) Pads.Buzz();
      Audio.Click(a == Act.Ok ? "ok" : a == Act.Back ? "back" : "move");
      if (top.On && top.Do(a)) return;
      if (Top.Do(a)) return;
      if (a == Act.Up && Top.Tabs) { top.Enter(); return; }
      if (a == Act.Back) Back_();
      else if ((a == Act.PrevTab || a == Act.NextTab) && Top.Tabs) {
        var t = TabIds; int k = Array.IndexOf(t, Tab) + (a == Act.NextTab ? 1 : -1); if (k >= 0 && k < t.Length) GoTab(t[k]);
      } else if (a == Act.Settings && !(Top is Wizard)) Menus.Quick(this);
    } catch (Exception e) { Log.Error("action " + a, e); Log.Write(e.StackTrace ?? ""); Toast(L.T("oops")); }
  }
  void OnDrop(object s, DragEventArgs e) {
    var f = e.Data.GetData(DataFormats.FileDrop) as string[];
    if (f != null) foreach (string x in f) if (System.IO.Directory.Exists(x)) Menus.AddFolder(this, x);
    else if (x.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) ThemeFile.Open(this, x);
    else AddFile(x, Tab == "apps");
  }
  public void AddFile(string f, bool app) {
    var g = Library.AddFile(f, app);
    Toast(g == null ? L.T("add.no") : L.T("add.done", g.Title));
    if (g != null && !app) FetchArt(new[] { g });
  }

  // F12: a picture of the launcher itself, for bug reports and for showing a theme
  void Picture() {
    try {
      string f = Paths.In("pictures", Settings.Stamp(DateTime.Now, "yyyy-MM-dd HH-mm-ss-fff") + ".png");
      System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(f));
      var r = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Root.ActualWidth, (int)Root.ActualHeight, 96, 96,
          PixelFormats.Pbgra32);
      Back.Aside(() => r.Render(Root));
      var p = new System.Windows.Media.Imaging.PngBitmapEncoder();
      p.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(r));
      using (var o = System.IO.File.Create(f)) p.Save(o);
      Toast(L.T("picture.saved"));
    } catch (Exception e) { Log.Error("picture", e); }
  }

  // ---------- popups and short messages ----------
  public void Show(Popup p) {
    Awake();      // a question must be seen, for example the countdown before the PC turns off
    ClosePop();
    Pop = p;
    over.Children.Add(p);
    p.Build(this);
    hints.Draw();
    Voice.Soon(this);
  }
  public void ClosePop() { if (Pop == null) return; over.Children.Remove(Pop); Pop = null; hints.Draw(); Focus(); }
  public void Toast(string text, string button = null, Action undo = null) {
    HideToast();
    Voice.Say(this, text);
    var s = new StackPanel { Orientation = Orientation.Horizontal };
    var says = Ui.Say(text, 19, Theme.Ink);
    says.TextWrapping = TextWrapping.Wrap;
    says.MaxWidth = button == null ? 850 : 620;
    says.MaxHeight = 90;
    s.Children.Add(says);
    if (button != null) {
      var sign = HintBar.Glyph(Act.Menu, PadMode);
      sign.Margin = new Thickness(26, -2, 0, -2);
      s.Children.Add(sign);
      var b = Ui.Say(button, 19, Theme.Accent, true);
      b.Margin = new Thickness(10, 0, 0, 0);
      b.VerticalAlignment = VerticalAlignment.Center;
      s.Children.Add(b);
    }
    toast = new Border {
      Background = Theme.Panel, CornerRadius = new CornerRadius(14), Padding = new Thickness(24, 14, 24, 16), Child = s,
      MaxWidth = 900
    };
    if (undo != null) Ui.Click(toast, () => { HideToast(); undo(); });
    toastDo = undo;
    toast.Measure(new Size(900, 200));
    over.Children.Add(Ui.At(toast, (W - toast.DesiredSize.Width) / 2, 826 - toast.DesiredSize.Height));
    // a long message needs more time to be read
    toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(undo == null ? 3.5 : 6, 1.5 + text.Length * .06)) };
    var t = toastTimer;
    t.Tick += (o, e) => { t.Stop(); if (t == toastTimer) HideToast(); };
    if (!Ui.Still) t.Start();
  }
  // A message that nobody asked for
  public void Tell(string text) { if (!Dnd.On) Toast(text); }
  public void Hint() { hints.Draw(); }
  public void SoundChanged() { top.Again(); }
  // Another window lies over the launcher (YouTube): nothing plays under it
  bool covered; public void Cover(bool on) { covered = on; used = DateTime.UtcNow; Calm(); }
  void HideToast() { if (toast != null) over.Children.Remove(toast); toast = null; toastDo = null; }

  // ---------- games ----------
  public void Play(Game g) { Play(g, false); }
  void Play(Game g, bool asked) {
    if (Runner.Now != null && Runner.Now.Id == g.Id) { if (!Runner.Show(g)) Toast(L.T("run.already")); return; }
    if (!asked && YakL.Ready.Asks(this, g, () => Play(g, true))) return;
    string bad = Runner.Start(g);
    if (bad != null) { Toast(L.T(bad)); return; }
    if (Settings.Bool("bootScreen") && !g.IsApp && !Test.NoDialogs) { Starting(g); return; }
    Toast(L.T("run.start", g.Title));
    if (Settings.Str("onLaunch") == "minimize" && !g.IsApp) {
      var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
      t.Tick += (s, e) => { t.Stop(); if (Runner.Now == null && IsActive) return; Rest(); };
      t.Start();
    }
  }
  Boot boot;
  bool Booting { get { return boot != null && !boot.Over; } }
  public void Starting(Game g) {
    if (Booting) boot.Drop();
    ClosePop();
    boot = new Boot(this, g, game => {
      Rest();
      Calm();
      if (game) Work.Run("front", () => { System.Threading.Thread.Sleep(200); Runner.Show(g); });
    });
    Root.Children.Add(boot);
    Calm();
  }
  // A shortcut of one game. A game that is not known yet may be found by the search that is just running
  string waits;
  public void PlayId(string id) {
    if (Settings.Bool("firstRun")) return;
    var g = Library.Find(id);
    if (g != null) { waits = null; ClosePop(); Play(g); }
    else if (scanning && waits == null) waits = id;
    else { waits = null; Toast(L.T("run.gone")); }
  }
  void Rest() {
    if (Settings.Str("onLaunch") == "minimize" && WindowState != WindowState.Minimized) WindowState = WindowState.Minimized;
  }
  volatile bool scanning;
  bool again;
  public bool Scanning { get { return scanning; } }
  public void Rescan(bool tell) {
    if (Ui.Still) return;
    // A folder was added while the search was running: one more search follows
    if (scanning) { again = true; return; }
    scanning = true;
    scanned = DateTime.UtcNow;
    if (tell) Toast(L.T("scan.go"));
    Work.Run("scan", () => {
      int n = 0;
      try { n = Library.Scan(); } finally { scanning = false; }
      Later(() => {
        if (tell) Toast(n > 0 ? L.T("scan.new", n) : L.T("scan.same", Library.Games().Count));
        if (waits != null) PlayId(waits);
        if (again) { again = false; Rescan(false); }
        Runner.Notice();
      });
      FetchArt(Library.Each);
      Mods.Refresh(Library.Each);
    });
  }
  // Games installed in the meantime appear by themselves
  DateTime scanned = DateTime.UtcNow;
  void Fresher(double minutes) {
    if (Runner.Now == null && !Settings.Bool("firstRun") && (DateTime.UtcNow - scanned).TotalMinutes > minutes) Rescan(false);
  }
  bool warned;
  // Once, while the launcher is on the screen
  void PadLow() {
    if (saver != null) return;
    var p = Pads.Current;
    if (p == null || p.Battery < 0 || p.Charging || p.Battery > 25) warned = false;
    else if (p.Battery <= 15 && !warned && toast == null) { warned = true; Tell(L.T("pad.low", p.Name, p.Battery)); }
  }
  static readonly object artGate = new object();
  volatile bool artMissed;      // there was no internet: tried again a little later
  public void FetchArt(IEnumerable<Game> l) {
    var games = l.ToList();
    Work.Run("art", () => {
      lock (artGate) {
        int n = 0;
        foreach (var g in games) {
          if (!Net.Allowed) { artMissed = Net.Lost; break; }
          bool got = false;
          try { got = Online.Fetch(g); } catch (Exception e) { Log.Error("art of " + g.Title, e); }
          if (got) { n++; if (n % 6 == 1) Later(ArtFresh); }
        }
        Library.KeepFound();
        if (n > 0) Later(ArtFresh);
      }
      Online.Ahead(games);
    });
  }
  void ArtFresh() { if (Top != null) Top.Fresh(); }

  // ---------- window ----------
  // Quiet when nobody looks: no video, no moving picture, no pad polling
  bool Seen { get { return IsVisible && WindowState != WindowState.Minimized && (IsActive || Runner.Now == null); } }
  bool Hush { get { return !Ui.Still && (!Seen || covered || Runner.Now != null || saver != null || Booting); } }
  void Calm() {
    bool see = Seen;
    if (Back != null) { Back.Pause(Hush); Back.Hear(); }
    if (see && resting) { Runner.Notice(); Fresher(2); }
    if (see) { padTimer.Start(); slow.Start(); top.Tick(); } else { padTimer.Stop(); slow.Stop(); }
    Pads.Idle = !see && !covered;      // the controller moves the cursor over YouTube, also beside a running game
    if (!see || covered || saver != null) Music.Stop(); else if (Top is GamePage) ((GamePage)Top).Sing();
    if (see && asleep) { asleep = false; Rebuild(); }
    // A game needs the memory more: all pages are dropped and built again when the launcher is back
    if (!see && !asleep && Runner.Now != null && WindowState == WindowState.Minimized && !(Top is Wizard)) {
      asleep = true; ClosePop(); foreach (var s in stack) s.Leave(); stack.Clear(); host.Children.Clear(); Back.Release();
      resting = false;
    }
    if (!see && !resting && hwnd != IntPtr.Zero) Memory.Trim(true);
    resting = !see;
  }
  bool resting, asleep;
  // Late in the evening the picture gets darker, until seven in the morning
  public static double Dark(int percent, int from, DateTime now) {
    int h = now.Hour;
    bool late = from >= 12 ? h >= from || h < 7 : h >= from && h < 7;
    return late ? Math.Max(0, Math.Min(60, percent)) / 100.0 : 0;
  }
  void Dusk() {
    double v = Ui.Still ? 0 : Dark(Settings.Int("night"), Settings.Int("nightFrom"), DateTime.Now);
    night.Opacity = v;
    night.Visibility = v > 0 ? Visibility.Visible : Visibility.Collapsed;
  }
  bool saving;      // the charger was pulled out or put back while the launcher is open
  void Slow() {
    if (saving != Mains.Save) { saving = !saving; Back.Pause(true); Back.Pause(Hush); top.Again(); }
    top.Tick();
    Dusk();
    if ((DateTime.UtcNow - used).TotalSeconds > 3) Memory.Trim(false);
    if (artMissed && Net.Allowed) { artMissed = false; FetchArt(Library.Games()); }
    Fresher(10);
    PadLow();
    var odd = Pop == null && toast == null && saver == null && !(Top is Wizard) && Runner.Now == null && !Dnd.On ? XPad.Strange : null;
    if (odd != null && !XPad.Asked(odd.Key)) XPad.Offer(this, odd);
    int idle = Settings.Int("idleMinutes");
    if (idle > 0 && !covered && (DateTime.UtcNow - used).TotalMinutes >= idle && WindowState != WindowState.Minimized) {
      if (Settings.Str("idleDo") == "saver") Rest_(); else { used = DateTime.UtcNow; WindowState = WindowState.Minimized; }
    }
  }
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int flags);
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  bool placed, big;      // the window mode: it has its place, it is maximized
  // Where the window was left, when that place still exists. Otherwise in the middle, never larger than the screen
  public static Rect Room(string saved, Rect area, Rect all) {
    var v = new List<double>();
    foreach (string p in (saved ?? "").Split(',')) {
      double d;
      if (double.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) v.Add(d);
    }
    if (v.Count == 4 && v[2] >= 400 && v[3] >= 250 && v[2] <= all.Width + 40 && v[3] <= all.Height + 40
        && all.Contains(new Point(v[0] + v[2] / 2, v[1] + 16))) return new Rect(v[0], v[1], v[2], v[3]);
    double w = Math.Min(1280, area.Width * .94), h = Math.Min(w * 9 / 16, area.Height * .94);
    return new Rect(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2, w, h);
  }
  void Remember() {
    if (!placed || Ui.Still) return;
    var r = WindowState == WindowState.Normal ? new Rect(Left, ((Window)this).Top, ActualWidth, ActualHeight) : RestoreBounds;
    if (r.IsEmpty || double.IsNaN(r.X) || r.Width < 1) return;
    string at = string.Join(",", new[] { r.X, r.Y, r.Width, r.Height }
        .Select(d => Math.Round(d).ToString(System.Globalization.CultureInfo.InvariantCulture)));
    if (at != Settings.Str("windowAt")) Settings.Quiet("windowAt", at);
    if (big != Settings.Bool("windowBig")) Settings.Quiet("windowBig", big);
  }
  public void Place() {
    if (hwnd == IntPtr.Zero) return;
    if (!Settings.Bool("fullscreen")) {
      if (placed) return;
      WindowStyle = WindowStyle.SingleBorderWindow;
      ResizeMode = ResizeMode.CanResize;
      var r = Room(Settings.Str("windowAt"), SystemParameters.WorkArea, new Rect(SystemParameters.VirtualScreenLeft,
          SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight));
      Left = r.X;
      Top_(r.Y);
      Width = r.Width;
      Height = r.Height;
      big = Settings.Bool("windowBig");
      placed = true;
      if (big && WindowState == WindowState.Normal) WindowState = WindowState.Maximized;
      return;
    }
    Remember();
    placed = big = false;
    WindowState = WindowState.Normal;
    WindowStyle = WindowStyle.None;
    ResizeMode = ResizeMode.NoResize;
    var all = System.Windows.Forms.Screen.AllScreens;
    var m = all.FirstOrDefault(x => x.DeviceName == Settings.Str("monitor")) ?? System.Windows.Forms.Screen.PrimaryScreen;
    var b = m.Bounds;
    SetWindowPos(hwnd, IntPtr.Zero, b.X, b.Y, b.Width, b.Height, 0x14 | 0x20);
  }
  void Top_(double v) { ((Window)this).Top = v; }
  protected override void OnSourceInitialized(EventArgs e) {
    base.OnSourceInitialized(e); hwnd = new WindowInteropHelper(this).Handle; Place(); HotKey.Start(this, hwnd);
  }
  // WPF puts the window at its own place while showing it, so ours is set once more afterwards
  protected override void OnContentRendered(EventArgs e) {
    base.OnContentRendered(e); if (WindowState != WindowState.Minimized) { Place(); Guard.Shown = true; }
  }
  public void Wake() {
    if (!IsVisible) Show();
    if (WindowState == WindowState.Minimized) WindowState = big ? WindowState.Maximized : WindowState.Normal;
    Place();
    Guard.Shown = true;
    // Windows lets a program come to the front only after some input. This key does nothing at all
    if (!Test.NoDialogs && hwnd != IntPtr.Zero) {
      keybd_event(0xE8, 0, 0, UIntPtr.Zero);
      keybd_event(0xE8, 0, 2, UIntPtr.Zero);
      SetForegroundWindow(hwnd);
    }
    Activate();
    Awake();
  }
  protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { Remember(); Quitting = true; base.OnClosing(e); }
  public void Ready() {
    Pads.Plugged += (p, on) => Later(() => {
      if (IsActive) Tell(L.T(on ? "pad.on" : "pad.off", p.Name));
      hints.Draw();
      top.Again();
      if (Top is Setup) Top.Fresh();
    });
    // The big button in the middle of a controller, held down: from the game to the launcher and back
    Pads.Called += () => Later(() => {
      if (!IsActive) Wake(); else if (Runner.Now != null) Runner.Show(Runner.Now);
    });
    Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (s, e) => Later(() => {
      if (IsVisible && WindowState != WindowState.Minimized && Runner.Now == null) Place();
    });
    Runner.Noticed += g => Later(() => { Thief.Start(Dispatcher); Calm(); Fresh(); });
    Runner.Left += g => Later(() => { Thief.Stop(); Calm(); Fresh(); });
    Runner.Died += (g, at) => Work.Run("crash", () => Crash.After(this, g, at));
    Runner.Started += g => Later(() => { Thief.Start(Dispatcher); if (!Booting) Rest(); Calm(); Fresh(); });
    Runner.Ended += g => Later(() => {
      Thief.Stop();
      if (Settings.Str("onLaunch") != "stay") Wake(); Calm(); Fresh();
      if (Runner.LastRun < 25) Tell(L.T("run.short", g.Title));
      else if (Runner.LastRun >= 60) Tell(L.T("run.played", g.Title, L.Hours(Runner.LastRun)));
    });
    Runner.Ended += g => {
      var at = Runner.Began.AddSeconds(-5); Work.Run("crash", () => Crash.After(this, g, at));
    };
    Runner.Ended += Saves.After;
    Pads.Begin();
    Knob.Start(Dispatcher);
    Updates.Start(this);
    if (!Settings.Bool("firstRun")) Rescan(false);
  }
}
}
