// The first start: language, look, monitor, speed, games, controller. A press chooses and stays on the page, "Continue" is
// always at the same place, a second press on what is chosen goes on too. Everything can be changed later in the settings.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace YakL {

class Wizard : Screen {
  int step, sel;
  bool onNext;
  public int Step { get { return step; } }
  public int Sel { get { return onNext ? -1 : sel; } }
  readonly List<Border> opts = new List<Border>();
  Border next;
  ScrollViewer roll;
  List<Entry> items = new List<Entry>();
  static bool scanned;
  // Not chosen yet: the first page is in English, and the recommended speed is taken
  static bool spoken;
  static string speed = "";
  int cols = 1;
  double cellH;
  TextBlock padLine;
  DispatcherTimer timer;
  readonly HashSet<Act> tried = new HashSet<Act>();
  readonly HashSet<Btn> lit = new HashSet<Btn>();
  readonly Dictionary<Btn, Border> lamps = new Dictionary<Btn, Border>();
  string lampsFor = "";
  const double RowW = 860, NextY = 762;

  // The question about the monitor is only for those who have several
  public static string[] Steps {
    get {
      bool many = !Ui.Still && System.Windows.Forms.Screen.AllScreens.Length > 1;
      return new[] { "language", "look", "monitor", "speed", "games", "pad", "ready" }.Where(s => s != "monitor" || many).ToArray();
    }
  }
  string Now { get { var s = Steps; return s[Math.Min(step, s.Length - 1)]; } }
  // selected: the row to stay on after the window was drawn again, -1 is the button "Continue", -2 chooses by itself
  public Wizard(Win w, int from, int selected = -2) : base(w) { step = from; sel = selected; }
  public override string[] Hints { get { return step == 0 ? new[] { "Ok|hint.ok" } : new[] { "Ok|hint.ok", "Back|hint.back" }; } }
  public override void Open() {
    if (YakL.Voice.Wanted()) Settings.Quiet("voice", true);
    Win.Back.Show(Demo.Games[5]);
    Win.Back.Strength(.35);
    if (Settings.Str("language") != "") spoken = true;
    else if (step == 0 && !spoken) L.Use("en");
    int had = sel;
    Enter();
    if (had == -1) onNext = true; else if (had >= 0 && items.Count > 0) { sel = Math.Min(had, items.Count - 1); onNext = false; }
    Paint();
    Win.Hint();
  }
  public override string Heading { get { return L.T("wiz." + Now) + ". " + L.T("wiz." + Now + ".text", AppInfo.Name); } }
  public override string Voice {
    get { return onNext || sel >= items.Count ? YakL.Voice.Words(next) : YakL.Voice.Of(items[sel], false); }
  }
  public override void Leave() { if (timer != null) timer.Stop(); }
  public override void Fresh() { if (Now == "games") Draw(); }
  // A weak PC gets a light preset at once: little memory, no real graphics card, or few processor threads
  public static string Suggested(double gb, int tier, int threads) {
    return tier < 2 || gb < 5 || threads <= 2 ? "low" : gb < 9 || threads <= 4 ? "balanced" : "full";
  }
  // Measured with the pages open, rounded up. While a game runs the launcher gives most of it back
  public static int MemoryOf(string preset) { return preset == "full" ? 200 : preset == "balanced" ? 120 : 100; }
  static double Memory() {
    try { return new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory / 1073741824.0; } catch { return 8; }
  }

  // ---------- moving between the pages ----------
  void Enter() {
    tried.Clear();
    lit.Clear();
    sel = 0;
    onNext = false;
    Draw();
    int chosen = items.FindIndex(e => e.Check != null && e.Check());
    string s = Now;
    if (s == "language" && !spoken) chosen = L.List.FindIndex(l => l.Key == Windows());
    if (chosen > 0 && s != "games") sel = chosen;
    onNext = s == "games" || s == "pad" || s == "ready" || items.Count == 0;
    Paint();
    if (Ui.Still) return;
    BeginAnimation(OpacityProperty, null);
    Opacity = 0;
    Ui.Move(this, OpacityProperty, 1, 240);
  }
  // The language of Windows, without changing what is on the screen
  static string Windows() {
    string was = L.Code;
    L.Use("");
    string r = L.Code;
    L.Use(was);
    return r;
  }
  void Next() {
    string s = Now;
    if (s == "language" && !spoken) { spoken = true; Settings.Quiet("language", Windows()); L.Use(Settings.Str("language")); }
    if (s == "speed") {
      Settings.Preset = speed;
    }
    if (s == "ready") { Finish(false); return; }
    step++;
    Enter();
    Win.Hint();
  }
  void Finish(bool demo) {
    if (timer != null) timer.Stop();
    if (demo) Settings.Set("demo", true);
    Settings.Set("firstRun", false);
    Win.Rebuild();
    Win.Rescan(false);
  }

  // ---------- drawing ----------
  void Draw() {
    Children.Clear();
    opts.Clear();
    lamps.Clear();
    padLine = null;
    cols = 1;
    cellH = 0;
    if (timer != null) timer.Stop();
    string s = Now;
    double x = Win.Side + 40;
    for (int k = 0; k < Steps.Length; k++)
      Children.Add(Ui.At(new Border {
        Width = 54, Height = 5, CornerRadius = new CornerRadius(3), Background = k <= step ? Theme.Accent : Theme.Hover
      }, x + k * 64, 96));
    Children.Add(Ui.At(Ui.Say(L.T("wiz." + s), 48, Theme.Ink, true), x, 130));
    var d = Ui.Wrap(L.T("wiz." + s + ".text", AppInfo.Name), 21, Theme.Dim, 820);
    d.Measure(new Size(820, 400));
    Children.Add(Ui.At(d, x, 204));
    double y = 204 + d.DesiredSize.Height + 26;
    items = new List<Entry>();
    if (s == "language") Languages();
    if (s == "look") Looks();
    if (s == "monitor") Monitors();
    if (s == "speed") Speeds();
    if (s == "games") y = Games(x, y);
    if (s == "pad") y = Controller(x, y);
    if (s == "ready")
      items.Add(new Entry { Text = L.T("empty.demo"), Help = L.T("wiz.demo.help"), Do = () => Finish(true) });

    if (items.Count == 0) onNext = true;
    sel = Math.Max(0, Math.Min(sel, items.Count - 1));
    var list = new WrapPanel { Width = RowW + 8 };
    roll = new ScrollViewer {
      Content = list, Width = RowW + 8, MaxHeight = Math.Max(80, NextY - 14 - y), VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
      Focusable = false
    };
    Children.Add(Ui.At(roll, x, y));
    for (int k = 0; k < items.Count; k++) {
      int me = k;
      var b = s == "look" ? Sample(items[k]) : Row(items[k]);
      Ui.Click(b, () => { sel = me; onNext = false; Paint(); Press(); },
          () => { if (sel != me || onNext) { sel = me; onNext = false; Paint(); } });
      opts.Add(b);
      list.Children.Add(b);
    }
    cellH = opts.Count == 0 ? 0 : opts[0].Height + 8;
    next = Ui.Pill("", L.T(s == "ready" ? "wiz.go" : "wiz.next"), 22);
    next.MinWidth = 220;
    Ui.Click(next, () => { onNext = true; Paint(); Next(); }, () => { if (!onNext) { onNext = true; Paint(); } });
    Children.Add(Ui.At(next, x, NextY));
    Paint();
  }
  Border Row(Entry e) {
    var g = new Grid { Margin = new Thickness(24, 0, 24, 2) };
    var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, e.Check == null ? 0 : 40, 0) };
    p.Children.Add(new TextBlock { Text = e.Text, FontSize = 22, TextTrimming = TextTrimming.CharacterEllipsis });
    if (e.Help != "")
      p.Children.Add(new TextBlock {
        Text = e.Help, FontSize = Ui.Size(16), Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis
      });
    g.Children.Add(p);
    if (e.Check != null) {
      var i = Ui.Icon("", 20, Theme.Ink);
      i.HorizontalAlignment = HorizontalAlignment.Right;
      g.Children.Add(i);
    }
    return new Border {
      Child = g, Width = (RowW + 8) / cols - 8, Height = e.Help != "" ? 82 : 62, CornerRadius = new CornerRadius(14),
      Margin = new Thickness(0, 0, 8, 8)
    };
  }
  void Paint() {
    if (next == null) return;
    Ui.Light(next, onNext);
    bool boxes = Now == "games";
    for (int k = 0; k < opts.Count; k++) {
      bool on = k == sel && !onNext, yes = items[k].Check != null && items[k].Check();
      var g = opts[k].Child as Grid;
      if (g == null) { opts[k].BorderBrush = on ? Theme.Accent : yes ? Theme.Dim : Brushes.Transparent; continue; }
      opts[k].Background = on ? Theme.Accent : Theme.Panel;
      var l = ((StackPanel)g.Children[0]).Children.OfType<TextBlock>().ToList();
      l[0].Foreground = on ? Theme.OnAccent : Theme.Ink;
      if (l.Count > 1) { l[1].Foreground = on ? Theme.OnAccent : Theme.Dim; l[1].Opacity = on ? .75 : 1; }
      if (g.Children.Count > 1) {
        var i = (TextBlock)g.Children[1];
        i.Text = boxes ? (yes ? "\uE73A" : "\uE739") : yes ? "\uE73E" : "";
        i.Foreground = l[0].Foreground;
      }
    }
    if (onNext || cellH <= 0) return;
    double top = opts.Take(sel / cols * cols).Where((o, k) => k % cols == 0).Sum(o => o.Height + 8), end = top + opts[sel].Height + 8;
    if (top < roll.VerticalOffset) roll.ScrollToVerticalOffset(top);
    else if (end > roll.VerticalOffset + roll.MaxHeight) roll.ScrollToVerticalOffset(end - roll.MaxHeight);
  }

  // ---------- pages ----------
  void Languages() {
    cols = 3;
    foreach (var l in L.List) {
      var c = l;
      items.Add(new Entry { Text = c.Value, Check = () => spoken && L.Code == c.Key, Do = () => {
        spoken = true;
        Settings.Quiet("language", c.Key);
        L.Use(c.Key);
        Draw();
        Win.Hint();
      } });
    }
  }
  void Looks() {
    cols = 4;
    foreach (var x in Theme.All.Take(12)) {
      var t = x;
      items.Add(new Entry { Text = Theme.NameOf(t), Check = () => Settings.Str("theme") == t.Id, Do = () => Settings.Set("theme", t.Id) });
    }
  }
  // A small picture of the launcher in the colours of the theme
  Border Sample(Entry e) {
    var t = Theme.All.First(x => Theme.NameOf(x) == e.Text);
    Func<Color, Brush> b = c => new SolidColorBrush(c);
    const double w = 201, h = 104;
    var p = new Canvas { Width = w, Height = h, Background = b(t.Bg), ClipToBounds = true };
    p.Children.Add(Ui.At(new Border { Width = 60, Height = 8, CornerRadius = new CornerRadius(4), Background = b(t.Ink) }, 14, 16));
    p.Children.Add(Ui.At(new Border { Width = 96, Height = 5, CornerRadius = new CornerRadius(3), Background = b(t.Dim) }, 14, 32));
    for (int k = 0; k < 4; k++)
      p.Children.Add(Ui.At(new Border {
        Width = 36, Height = 46, CornerRadius = new CornerRadius(5), Background = b(k == 0 ? t.Hover : t.Panel), BorderBrush = b(t.Accent),
        BorderThickness = new Thickness(k == 0 ? 2.5 : 0)
      }, 14 + k * 45, 48));
    var n = Ui.Say(e.Text, 17, Theme.Ink);
    n.Margin = new Thickness(6, 7, 6, 0);
    var s = new StackPanel();
    s.Children.Add(p);
    s.Children.Add(n);
    return new Border {
      Child = s, Width = (RowW + 8) / cols - 8, Height = 146, Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(8),
      BorderThickness = new Thickness(3), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent
    };
  }
  void Monitors() {
    int n = 0;
    foreach (var x in System.Windows.Forms.Screen.AllScreens.OrderBy(m => m.Primary ? 0 : 1).ThenBy(m => m.Bounds.X)) {
      n++;
      string id = x.Primary ? "" : x.DeviceName, size = x.Bounds.Width + "×" + x.Bounds.Height;
      items.Add(new Entry {
        Text = (x.Primary ? L.T("monitor.main") : L.T("monitor.n") + " " + n) + "   ·   " + size,
        Check = () => Settings.Str("monitor") == id, Do = () => { Settings.Set("monitor", id); Paint(); }
      });
    }
  }
  void Speeds() {
    string best = Suggested(Memory(), RenderCapability.Tier >> 16, Environment.ProcessorCount);
    if (speed == "") speed = best;
    foreach (string p in new[] { "full", "balanced", "low" }) {
      string q = p;
      items.Add(new Entry {
        Text = L.T("preset." + q) + " (" + L.T("wiz.memory", MemoryOf(q)) + ")", Help = L.T("preset." + q + ".help")
            + (q == best ? "   ·   " + L.T("wiz.best") : ""), Check = () => speed == q, Do = () => { speed = q; Paint(); }
      });
    }
  }
  double Games(double x, double y) {
    if (!scanned && !Ui.Still) { scanned = true; Win.Rescan(false); }
    var by = Library.All.Where(g => g.Store != "demo").GroupBy(g => g.Store).Select(g => Stores.NameOf(g.Key) + ": " + g.Count()).ToList();
    var f = Ui.Wrap(Win.Scanning && by.Count == 0 ? L.T("scan.go") : by.Count == 0 ? L.T("wiz.nogames") : "✓  " + L.T("wiz.found")
        + "  " + string.Join("   ·   ", by), 20, Theme.Ink, RowW);
    f.Measure(new Size(RowW, 200));
    Children.Add(Ui.At(f, x, y));
    y += f.DesiredSize.Height + 26;
    Children.Add(Ui.At(Ui.Say(L.T("wiz.folders"), 24, Theme.Ink, true), x, y));
    y += 46;
    var own = Settings.List("folders");
    Func<string, bool> has = p => Settings.List("folders").Contains(p, StringComparer.OrdinalIgnoreCase);
    var guess = Folders.Suggest();
    foreach (string p in guess.Take(4).Concat(own).Distinct(StringComparer.OrdinalIgnoreCase)) {
      string q = p;
      items.Add(new Entry {
        Text = q, Help = guess.Contains(q, StringComparer.OrdinalIgnoreCase) ? L.T("wiz.looks") : "", Check = () => has(q), Do = () => {
          if (has(q)) Settings.Set("folders", Settings.List("folders").Where(z => !z.Equals(q, StringComparison.OrdinalIgnoreCase)).ToArray());
          else Menus.AddFolder(Win, q);
          Paint();
        }
      });
    }
    items.Add(new Entry { Text = L.T("wiz.other"), Do = () => { Menus.PickFolder(Win); if (Win.TopScreen == this) Draw(); } });
    return y;
  }

  // ---------- the controller ----------
  static readonly Btn[] Lamps = {
    Btn.South, Btn.East, Btn.West, Btn.North, Btn.LB, Btn.RB, Btn.LT, Btn.RT, Btn.Left, Btn.Up, Btn.Down, Btn.Right, Btn.Select,
    Btn.Start, Btn.L3, Btn.R3
  };
  static string Sign(Btn b, string kind) {
    int k = Array.IndexOf(new[] { Btn.South, Btn.East, Btn.West, Btn.North, Btn.LB, Btn.RB, Btn.LT, Btn.RT, Btn.Start }, b);
    if (k >= 0)
      return HintBar.Sign(new[] { Act.Ok, Act.Back, Act.Menu, Act.Search, Act.PrevTab, Act.NextTab, Act.PageUp, Act.PageDown,
          Act.Settings }[k], kind, false);
    return b == Btn.Left ? "←" : b == Btn.Up ? "↑" : b == Btn.Down ? "↓" : b == Btn.Right ? "→" : b == Btn.L3 ? "L3" : b == Btn.R3 ? "R3"
        : kind == "ps" ? "Create" : kind == "nintendo" ? "−" : "View";
  }
  double Controller(double x, double y) {
    padLine = Ui.Wrap("", 21, Theme.Ink, RowW);
    Children.Add(Ui.At(padLine, x, y));
    y += 48;
    var l = Pads.List;
    lampsFor = string.Join("|", l.Select(p => p.Key));
    padLine.Text = l.Count == 0 ? L.T("wiz.padno") : "✓  " + L.T("wiz.padon", string.Join(", ", l.Select(p => p.Name)));
    if (l.Count > 0) {
      var t = Ui.Wrap(L.T("wiz.try", HintBar.Sign(Act.Ok, Pads.Glyphs, Settings.Bool("padSwapOk"))), 19, Theme.Dim, RowW);
      t.Measure(new Size(RowW, 200));
      Children.Add(Ui.At(t, x, y));
      y += t.DesiredSize.Height + 18;
      var row = new WrapPanel { Width = RowW };
      foreach (var b in Lamps) {
        var n = Ui.Say(Sign(b, Pads.Glyphs), 19, Theme.Dim, true);
        n.HorizontalAlignment = HorizontalAlignment.Center;
        n.VerticalAlignment = VerticalAlignment.Center;
        lamps[b] = new Border {
          Child = n, Height = 56, MinWidth = 56, Padding = new Thickness(14, 0, 14, 2), Margin = new Thickness(0, 0, 10, 10),
          CornerRadius = new CornerRadius(28), Background = Theme.Panel
        };
        row.Children.Add(lamps[b]);
      }
      row.Measure(new Size(RowW, 400));
      Children.Add(Ui.At(row, x, y));
      y += row.DesiredSize.Height + 16;
      foreach (var b in lit) Lamp(b, false);
      var odd = XPad.Strange;
      if (odd != null) items.Add(new Entry { Text = L.T("xpad.title"), Help = L.T("xpad.short"), Do = () => XPad.Offer(Win, odd) });
    }
    if (timer == null) {
      timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
      timer.Tick += (o, e) => { if (padLine != null && lampsFor != string.Join("|", Pads.List.Select(p => p.Key))) Draw(); };
    }
    if (!Ui.Still) timer.Start();
    return y;
  }
  void Lamp(Btn b, bool down) {
    Border l;
    if (!lamps.TryGetValue(b, out l)) return;
    l.Background = down ? Theme.Accent : Theme.Hover;
    ((TextBlock)l.Child).Foreground = down ? Theme.OnAccent : Theme.Ink;
  }
  Btn was;
  public void PadLive(PadState s) {
    if (Now != "pad" || s.B == was) return;
    foreach (var b in Lamps) {
      bool down = (s.B & b) != 0;
      if (down) lit.Add(b);
      if (down || (was & b) != 0) Lamp(b, down);
    }
    was = s.B;
  }

  // ---------- input ----------
  void Press() {
    if (items.Count == 0) return;
    var e = items[sel];
    // The second press on what is already chosen goes on
    if (e.Check != null && Now != "games" && e.Check()) Next(); else e.Do();
  }
  public override bool Do(Act a) {
    // The first press of a button only shows that it works
    if (Now == "pad" && Win.PadMode && lamps.Count > 0 && tried.Add(a)) return true;
    int n = items.Count;
    if (a == Act.Ok) { if (onNext) Next(); else Press(); return true; }
    if (a == Act.Back) { if (step > 0) { step--; Enter(); Win.Hint(); } return true; }
    if (a == Act.Down && !onNext) {
      if (sel + cols < n) sel += cols; else if (sel / cols < (n - 1) / cols) sel = n - 1; else onNext = true;
    }
    else if (a == Act.Up && n > 0) { if (onNext) onNext = false; else if (sel >= cols) sel -= cols; }
    else if (a == Act.Left && !onNext && cols > 1) sel = Math.Max(0, sel - 1);
    else if (a == Act.Right && !onNext && cols > 1) sel = Math.Min(n - 1, sel + 1);
    else return true;
    Paint();
    return true;
  }
  // The wheel scrolls a long list, it does not choose
  public override void Wheel(int d) { if (roll != null) roll.ScrollToVerticalOffset(roll.VerticalOffset - d * 70); }
  // For snapshots
  public void Jump(int k) { step = k; scanned = true; Enter(); }
}

// A controller of an unknown maker works here, but most games know only Xbox ones. x360ce shows it to them as an Xbox controller.
// Nothing is downloaded by the launcher: it opens the site of the program
static class XPad {
  public const string Site = "https://www.x360ce.com/";
  // Not with an Xbox controller connected: perhaps such a program is running already. Wheels and flight sticks need no disguise
  public static PadInfo Pick(List<PadInfo> l) {
    if (l.Any(p => p.Kind == "xbox")) return null;
    return l.FirstOrDefault(p => p.Kind == "generic" && !System.Text.RegularExpressions.Regex.IsMatch(p.Name,
        @"wheel|racing|pedal|throttle|joystick|flight|hotas|rudder|yoke", Rx.Any));
  }
  public static PadInfo Strange { get { return Pick(Pads.List); } }
  // Once for every controller
  public static bool Asked(string key) {
    var l = Settings.Str("padAsked").Split(',').Where(x => x != "").ToList();
    if (l.Contains(key)) return true;
    l.Add(key);
    Settings.Quiet("padAsked", string.Join(",", l.Skip(Math.Max(0, l.Count - 20))));
    return false;
  }
  public static void Offer(Win w, PadInfo p) {
    w.Show(Popup.Ask(L.T("xpad.title"), L.T("xpad.text", p.Name), L.T("xpad.site"), () => Runner.Web(Site)));
  }
}
}
