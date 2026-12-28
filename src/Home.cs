// Covers, the home page and the grid with all games.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace YakL {

class Tile : Grid {
  public readonly Game G;
  readonly Border face, ring;
  readonly ScaleTransform grow = new ScaleTransform(1, 1);
  bool asked;
  readonly Win win;
  readonly double h;
  bool alive = true;
  public static double HeightNow {
    get { string s = Settings.Str("tile"); return s == "small" ? 195 : s == "large" ? 270 : 231; }
  }
  public static double WidthOf(double h) { return Math.Round(h * 2 / 3); }
  public Tile(Win w, Game g, double height, bool badge) {
    win = w;
    G = g;
    h = height;
    Width = WidthOf(h);
    Height = h;
    RenderTransform = grow;
    RenderTransformOrigin = new Point(.5, .5);
    face = new Border { CornerRadius = new CornerRadius(10), Background = Theme.Panel };
    Children.Add(face);
    ring = new Border {
      CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(3), BorderBrush = Theme.Accent,
      Margin = new Thickness(-6), Opacity = 0
    };
    Children.Add(ring);
    if (g.IsApp) {
      var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
      var i = new Image { Width = 56, Height = 56, Margin = new Thickness(0, 0, 0, 14) };
      s.Children.Add(i);
      var t = Ui.Wrap(g.Title, 17, Theme.Ink, Width - 24);
      t.TextAlignment = TextAlignment.Center;
      Ui.Lines(t, 3);
      s.Children.Add(t);
      face.Child = s;
      Loader.Ask(win.Dispatcher, () => alive, () => Pictures.Icon(g), b => i.Source = b, true);
      return;
    }
    if (badge && Settings.Bool("showStoreBadge") && g.Store != "demo")
      Children.Add(Chip(Stores.Badge(g.Store), HorizontalAlignment.Left));
    if (g.Fav) { var f = Chip("★", HorizontalAlignment.Right); Children.Add(f); }
    if (Runner.Now != null && Runner.Now.Id == g.Id) {
      var r = Chip(L.T("game.running"), HorizontalAlignment.Center);
      r.VerticalAlignment = VerticalAlignment.Bottom;
      r.Background = Theme.Good;
      Children.Add(r);
    }
    if (Settings.Bool("showNames")) {
      var n = Ui.Say(g.Title, 15, Theme.Dim);
      n.TextAlignment = TextAlignment.Center;
      n.VerticalAlignment = VerticalAlignment.Bottom;
      n.Margin = new Thickness(0, 0, 0, -27);
      Children.Add(n);
    }
  }
  static Border Chip(string s, HorizontalAlignment side) {
    var t = Ui.Say(s, 13, Brushes.White, true);
    return new Border {
      Child = t, Background = new SolidColorBrush(Color.FromArgb(185, 0, 0, 0)), CornerRadius = new CornerRadius(7),
      Padding = new Thickness(8, 2, 8, 4), Margin = new Thickness(7), HorizontalAlignment = side,
      VerticalAlignment = VerticalAlignment.Top
    };
  }
  // The picture is read only when the tile is about to be seen
  public void Read() {
    if (asked || G.IsApp) return;
    asked = true;
    Loader.Ask(win.Dispatcher, () => alive, () => Pictures.Cover(G, (int)(h * (Settings.Bool("sharpArt") ? 1.6 : 1))), b => {
      if (b == null) return; var i = new ImageBrush(b) { Stretch = Stretch.UniformToFill }; i.Freeze(); face.Background = i;
    }, true);
  }
  public void Select(bool on) {
    ring.Opacity = on ? 1 : 0;
    Panel.SetZIndex(this, on ? 2 : 0);
    Ui.Move(grow, ScaleTransform.ScaleXProperty, on ? 1.07 : 1, 150);
    Ui.Move(grow, ScaleTransform.ScaleYProperty, on ? 1.07 : 1, 150);
  }
  public void Release() { alive = false; }
}

class Home : Screen {
  readonly Canvas strip = new Canvas(), info = new Canvas();
  readonly TranslateTransform slide = new TranslateTransform();
  List<Game> games;
  readonly List<Tile> tiles = new List<Tile>();
  int sel;
  Border more;
  int ask;
  static string last = "";
  const int Most = 24;
  public Home(Win w) : base(w) { }
  public override Size Pull { get { return new Size(180, 0); } }
  public override bool Tabs { get { return true; } }
  public override string[] Hints {
    get {
      return games == null || games.Count == 0 ? new[] { "Ok|hint.ok", "Settings|hint.quick" } : OnMore ? new[] {
        "Ok|hint.ok", "Search|hint.search", "Settings|hint.quick"
      } : new[] {
        Settings.Str("okAction") == "play" ? "Ok|hint.play" : "Ok|hint.open", "Menu|hint.menu", "Search|hint.search",
        "Settings|hint.quick"
      };
    }
  }
  bool OnMore { get { return sel >= tiles.Count; } }
  public override string Heading { get { return L.T("tab.home") + (empty != null ? ". " + L.T("empty.title") + ". " + L.T("empty.text") : ""); } }
  public override string Voice {
    get {
      if (empty != null) return YakL.Voice.Words(empty[emptySel]);
      if (games == null || games.Count == 0 || OnMore) return YakL.Voice.Words(more);
      return YakL.Voice.Join(games[sel].Title, games[sel].Played >= 60 ? L.Hours(games[sel].Played) : "");
    }
  }
  double Step { get { return Tile.WidthOf(Tile.HeightNow) + 22; } } double RowY { get { return 810 - Tile.HeightNow; } }
  public override void Open() { Fresh(); }
  public override IEnumerable<FrameworkElement> Tiles {
    get { int from = (int)Math.Round(-to / Step); return tiles.Skip(Math.Max(0, from - 1)).Take((int)(Win.W / Step) + 2); }
  }
  public override void Leave() { ask++; foreach (var t in tiles) t.Release(); }
  public override void Fresh() {
    ask++;
    foreach (var t in tiles) t.Release();
    tiles.Clear();
    Children.Clear();
    strip.Children.Clear();
    info.Children.Clear();
    // the running game is always the first one
    games = Library.Games("recent").OrderBy(g => Runner.Now != null && Runner.Now.Id == g.Id ? 0 : 1).Take(Most).ToList();
    empty = null;
    if (games.Count == 0) { Empty(); return; }
    double h = Tile.HeightNow;
    strip.RenderTransform = slide;
    var old = strip.Parent as Canvas;
    if (old != null) old.Children.Remove(strip);
    var clip = new Canvas { Width = Win.W, Height = h + 80, ClipToBounds = true };
    clip.Children.Add(Ui.At(strip, Win.Side, 30));
    Children.Add(info);
    Children.Add(Ui.At(clip, 0, RowY - 30));
    for (int k = 0; k < games.Count; k++) {
      int me = k;
      var t = new Tile(Win, games[k], h, false);
      Ui.Click(t, () => { if (sel == me) Do(Act.Ok); else Go(me); });
      t.MouseRightButtonUp += (s, e) => { e.Handled = true; Go(me); Do(Act.Menu); };
      tiles.Add(t);
      strip.Children.Add(Ui.At(t, k * Step, 0));
    }
    var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
    all.Children.Add(Ui.Icon("\uE8A9", 34, Theme.Ink));
    var at = Ui.Say(L.T("tab.games"), 18, Theme.Ink);
    at.Margin = new Thickness(0, 14, 0, 0);
    at.HorizontalAlignment = HorizontalAlignment.Center;
    all.Children.Add(at);
    more = new Border {
      Child = all, Width = Tile.WidthOf(h), Height = h, CornerRadius = new CornerRadius(10), Background = Theme.Panel,
      BorderBrush = Theme.Accent
    };
    Ui.Click(more, () => Win.GoTab("games"));
    strip.Children.Add(Ui.At(more, games.Count * Step, 0));

    int was = games.FindIndex(g => g.Id == last); Go(Math.Max(0, was), true);
    if (Win.OnTop) Dull(true);
  }

  // Down and right is forward, as everywhere else where a row lies on its side
  public override void Wheel(int d) { if (games != null && games.Count > 0) Go(sel - d); }
  public override void Dull(bool on) {
    if (empty != null) { if (on) foreach (var b in empty) Ui.Light(b, false); else EmptyPaint(); return; }
    if (tiles.Count == 0) return;
    if (OnMore) more.BorderThickness = new Thickness(on ? 0 : 3); else tiles[sel].Select(!on);
  }
  public override bool Do(Act a) {
    if (games.Count == 0) return EmptyDo(a); var g = OnMore ? null : games[sel];
    if (a == Act.Left || a == Act.PageUp) { Go(sel - (a == Act.Left ? 1 : 5)); return true; }
    if (a == Act.Right || a == Act.PageDown) { Go(sel + (a == Act.Right ? 1 : 5)); return true; }
    if (a == Act.Search) { Win.GoTab("games"); ((GameGrid)Win.TopScreen).Find(); return true; }
    if (a == Act.Ok) {
      if (g == null) Win.GoTab("games");
      else if (Settings.Str("okAction") == "play") Win.Play(g);
      else Win.OpenGame(g);
      return true;
    }

    if (a == Act.Menu && g != null) { Menus.ForGame(Win, g); return true; }
    return a == Act.Down || a == Act.Menu;
  }
  void Go(int k, bool snap = false) {
    k = Math.Max(0, Math.Min(tiles.Count, k));
    if (k == sel && !snap) return;
    bool hintsChange = OnMore != k >= tiles.Count;
    sel = k;
    for (int i = 0; i < tiles.Count; i++) tiles[i].Select(i == sel);
    more.BorderThickness = new Thickness(OnMore ? 3 : 0);
    int fit = (int)((Win.W - Win.Side * 2 + 22) / Step), from = (int)Math.Round(-to / Step);
    if (sel < from + 1) from = sel - 1;
    if (sel > from + fit - 2) from = sel - fit + 2;
    from = Math.Max(0, Math.Min(Math.Max(0, tiles.Count + 1 - fit), from));
    to = -from * Step;
    Ui.Move(slide, TranslateTransform.XProperty, to, snap ? 0 : 240);
    for (int i = Math.Max(0, from - 2); i < Math.Min(tiles.Count, from + fit + 3); i++) tiles[i].Read();
    if (hintsChange) Win.Hint();
    if (OnMore) { info.Children.Clear(); Win.Back.Show(null); return; }
    last = games[sel].Id;
    Win.Back.Show(games[sel]);
    Win.Back.Strength(1);
    Info(games[sel]);
  }
  double to;
  void Info(Game g) {
    int me = ++ask;
    logo = null;
    if (g.Store == "demo") { Describe(g, null, L.T(g.WorkDir)); return; }
    // The name is written only when there is no logo to wait for: text that turns into a picture looks like a blink
    soon = Online.Local(g, "logo") != null;
    // What was loaded before is there at once, without the internet
    var had = Online.Peek(g);
    string about = had == null ? "" : had.About;
    Action<System.Windows.Media.Imaging.BitmapSource> show = b => { logo = b; soon = false; Describe(g, b, about); };
    if (soon) Describe(g, null, about);
    Loader.Ask(Win.Dispatcher, () => me == ask, () => Pictures.Logo(g), show, true);
    if (Ui.Still) return;
    Work.Run("facts", () => {
      System.Threading.Thread.Sleep(220);
      if (me != ask) return;
      var f = Online.Of(g);
      if (f != null) Win.Later(() => {
        if (me != ask || f.About == about) return;
        bool late = about == "";
        about = f.About;
        Describe(g, logo, about, late);
      });
    });
  }
  bool soon;
  System.Windows.Media.Imaging.BitmapSource logo;
  // The place for three lines is always kept: the name never jumps when the words come later or are short
  void Describe(Game g, System.Windows.Media.Imaging.BitmapSource pic, string words, bool late = false) {
    info.Children.Clear();
    double y = RowY - 58;
    var says = Ui.Wrap(words ?? "", 19, Theme.Ink, 720);
    Ui.Lines(says, 3);
    y -= says.MaxHeight;
    says.Opacity = late ? 0 : .86;
    info.Children.Add(Ui.At(says, Win.Side, y));
    if (late) Ui.Move(says, OpacityProperty, .86, 350);
    y -= 12;
    var m = Ui.Say(Meta(g), 18, Theme.Dim);
    y -= 26;
    info.Children.Add(Ui.At(m, Win.Side, y));
    y -= 22;
    if (pic != null) {
      var i = new Image { Source = pic, MaxWidth = 460, MaxHeight = 170, Stretch = Stretch.Uniform };
      Ui.Halo(i);
      i.Measure(new Size(460, 170));
      info.Children.Add(Ui.At(i, Win.Side, y - i.DesiredSize.Height));
    }
    else if (!soon) {
      var t = Ui.Wrap(g.Title, 52, Theme.Ink, 900);
      t.FontWeight = FontWeights.SemiBold;
      t.LineHeight = 60;
      t.MaxHeight = 122;
      t.Measure(new Size(900, 122));
      info.Children.Add(Ui.At(t, Win.Side, y - t.DesiredSize.Height));
    }
  }
  public static string Meta(Game g) {
    var l = new List<string>();
    if (Runner.Now != null && Runner.Now.Id == g.Id) l.Add(L.T("game.running"));
    l.Add(Stores.Badge(g.Store));
    if (g.Played >= 60) l.Add(L.Hours(g.Played));
    l.Add(L.Ago(g.LastTime));
    return string.Join("   ·   ", l);
  }

  // ---------- no games yet ----------
  List<Border> empty; int emptySel; Action[] emptyDo;
  void Empty() {
    Win.Back.Show(null);
    var t = Ui.Say(L.T("empty.title"), 44, Theme.Ink, true);
    Children.Add(Ui.At(t, Win.Side, 270));
    Children.Add(Ui.At(Ui.Wrap(L.T("empty.text"), 21, Theme.Dim, 760), Win.Side, 338));
    empty = new List<Border> {
      Ui.Pill("\uE8F4", L.T("folders.add")), Ui.Pill("\uE72C", L.T("quick.scan")), Ui.Pill("\uE7FC", L.T("empty.demo"))
    };
    emptyDo = new Action[] { () => Menus.PickFolder(Win), () => Win.Rescan(true), () => Settings.Set("demo", true) };
    double x = Win.Side;
    for (int k = 0; k < empty.Count; k++) {
      int me = k;
      Ui.Click(empty[k], emptyDo[k], () => { emptySel = me; EmptyPaint(); });
      empty[k].Measure(new Size(700, 80));
      Children.Add(Ui.At(empty[k], x, 470));
      x += empty[k].DesiredSize.Width + 14;
    }
    EmptyPaint();
  }
  void EmptyPaint() { for (int k = 0; k < empty.Count; k++) Ui.Light(empty[k], k == emptySel); }
  bool EmptyDo(Act a) {
    if (a == Act.Left || a == Act.Right) {
      emptySel = Math.Max(0, Math.Min(2, emptySel + (a == Act.Left ? -1 : 1))); EmptyPaint(); return true;
    }
    if (a == Act.Ok) { emptyDo[emptySel](); return true; }
    return a == Act.Down || a == Act.Menu || a == Act.Search;
  }
}

// All games, or all programs. Only visible tiles exist, so a thousand games open as fast as ten
class GameGrid : Screen {
  readonly bool apps;
  List<Game> list = new List<Game>();
  readonly Dictionary<int, Tile> shown = new Dictionary<int, Tile>();
  Canvas field;
  readonly TranslateTransform slide = new TranslateTransform();
  int sel, cols, bar = -1;
  double scroll;
  string find = "", filter = "";
  bool wheeled;        // scrolled with the wheel or a finger: stays there when the list is made anew
  public double Scroll { get { return scroll; } }
  readonly List<Border> chips = new List<Border>();
  readonly List<Action> chipDo = new List<Action>();
  const double Y0 = 176, ViewH = 654;
  public GameGrid(Win w, bool apps) : base(w) { this.apps = apps; }
  public override bool Tabs { get { return true; } }
  public override string[] Hints {
    get {
      return new[] {
        apps ? "Ok|hint.start" : Settings.Str("okAction") == "play" ? "Ok|hint.play" : "Ok|hint.open", "Menu|hint.menu", apps
        ? "Search|hint.add" : "Search|hint.search", "Settings|hint.quick"
      }.Concat(letters ? new[] { "PageDown|hint.letter" } : new string[0]).ToArray();
    }
  }
  public override string Heading { get { return L.T("tab." + (apps ? "apps" : "games")); } }
  public override string Voice {
    get { return bar >= 0 && bar < chips.Count ? YakL.Voice.Words(chips[bar]) : sel < list.Count ? list[sel].Title : ""; }
  }
  bool letters;        // a long list by name: from letter to letter, 3000 games are too many for pages
  double TH { get { return apps ? 170 : Tile.HeightNow; } }
  double TW { get { return Tile.WidthOf(TH); } }
  double GapY { get { return !apps && Settings.Bool("showNames") ? 44 : 24; } }
  public override void Open() { Win.Back.Strength(.32); Fresh(); }
  public override IEnumerable<FrameworkElement> Tiles { get { return shown.OrderBy(x => x.Key % cols + x.Key / cols * 2).Select(x => x.Value); } }
  public override void Leave() { foreach (var t in shown.Values) t.Release(); shown.Clear(); }
  public override void Fresh() {
    string was = sel < list.Count && sel >= 0 ? list[sel].Id : null;
    Leave();
    Children.Clear();
    chips.Clear();
    chipDo.Clear();
    var l = apps ? Library.Apps : Library.Games();
    if (filter == "fav") l = l.Where(g => g.Fav).ToList();
    else if (filter == "new") l = l.Where(g => g.LastTime == 0).ToList();
    else if (filter.StartsWith("tag:")) l = l.Where(g => Library.Tagged(g, filter.Substring(4))).ToList();
    else if (filter != "") l = l.Where(g => g.Store == filter).ToList();
    if (find != "") l = YakL.Find.In(l, find);
    list = l;
    double x = Win.Side;
    if (apps) Chip(ref x, "\uE710", L.T("apps.add"), () => Win.Push(Picker.ProgramsPage(Win)));
    else {
      Chip(ref x, "\uE721", find == "" ? L.T("hint.search") : "“" + find + "”  ✕", () => {
        if (find != "") { find = ""; Fresh(); } else Find();
      });
      Chip(ref x, "\uE8CB", L.T("sort." + Settings.Str("sort")), SortMenu);
      Chip(ref x, "\uE71C", FilterName(filter), FilterMenu);
      Chip(ref x, "\uE8B1", L.T("quick.random"), Random);
    }
    var c = Ui.Say(L.T(apps ? "count.apps" : "count.games", list.Count), 18, Theme.Dim);
    Canvas.SetRight(c, Win.Side);
    c.Measure(new Size(400, 50));
    Children.Add(Ui.At(c, Win.W - Win.Side - c.DesiredSize.Width, 118));
    var clip = new Canvas { Width = Win.W, Height = ViewH, ClipToBounds = true };
    field = new Canvas { RenderTransform = slide };
    clip.Children.Add(Ui.At(field, 0, 0));
    Children.Add(Ui.At(clip, 0, Y0));
    cols = Math.Max(1, (int)((Win.W - Win.Side * 2 + 22) / (TW + 22)));
    bool now = !apps && find == "" && Settings.Str("sort") == "name" && list.Count > cols * 6;
    if (letters != now) { letters = now; Win.Hint(); }
    if (list.Count == 0) {
      var t = Ui.Wrap(L.T(apps ? "apps.empty" : find != "" || filter != "" ? "find.none" : "empty.text"), 21, Theme.Dim, 760);
      Children.Add(Ui.At(t, Win.Side, 260));
      sel = 0;
      if (bar < 0) bar = 0;
      Paint();
      return;
    }
    int k = was == null ? -1 : list.FindIndex(g => g.Id == was);
    sel = k >= 0 ? k : Math.Min(sel, list.Count - 1);
    Go(sel, true);
  }
  void Chip(ref double x, string icon, string text, Action a) {
    var b = Ui.Pill(icon, text, 17);
    int me = chips.Count;
    chips.Add(b);
    chipDo.Add(a);
    Ui.Click(b, a, () => { if (bar != me) { bar = me; Paint(); } });
    b.Measure(new Size(600, 80));
    Children.Add(Ui.At(b, x, 106));
    x += b.DesiredSize.Width + 10;
  }
  bool dull;
  public override void Dull(bool on) { dull = on; Paint(); }
  void Paint() {
    for (int k = 0; k < chips.Count; k++) Ui.Light(chips[k], k == bar && !dull);
    foreach (var t in shown) t.Value.Select(t.Key == sel && bar < 0 && !dull);
  }
  double Gap { get { return cols < 2 ? 0 : (Win.W - Win.Side * 2 - cols * TW) / (cols - 1); } }
  void Go(int k, bool snap = false) {
    sel = Math.Max(0, Math.Min(list.Count - 1, k));
    double rowH = TH + GapY, y = sel / cols * rowH, max = Math.Max(0, ((list.Count - 1) / cols + 1) * rowH - ViewH + 24);
    if (!snap) wheeled = false;
    if (y < scroll && !wheeled) scroll = y;
    if (y + TH + 40 > scroll + ViewH && !wheeled) scroll = y + TH + 40 - ViewH;
    scroll = Math.Max(0, Math.Min(max, scroll));
    Show(snap);
    if (!apps && list.Count > 0) Win.Back.Show(list[sel]);
  }
  void Show(bool snap) {
    double rowH = TH + GapY;
    int a = Math.Max(0, ((int)(scroll / rowH) - 1) * cols), b = Math.Min(list.Count - 1, ((int)((scroll + ViewH) / rowH)
        + 2) * cols - 1);
    foreach (int k in shown.Keys.Where(k => k < a || k > b).ToList()) {
      shown[k].Release(); field.Children.Remove(shown[k]); shown.Remove(k);
    }
    for (int k = a; k <= b; k++)
      if (!shown.ContainsKey(k)) {
        int me = k;
        var t = new Tile(Win, list[k], TH, true);
        Action choose = () => { bar = -1; sel = me; Paint(); if (!apps) Win.Back.Show(list[me]); };
        Ui.Click(t, () => { if (sel == me) { bar = -1; Do(Act.Ok); } else choose(); }, () => { if (sel != me || bar >= 0) choose(); });
        t.MouseRightButtonUp += (s, e) => { e.Handled = true; bar = -1; sel = me; Paint(); Do(Act.Menu); };
        shown[k] = t;
        field.Children.Add(Ui.At(t, Win.Side + k % cols * (TW + Gap), 14 + k / cols * rowH));
        t.Read();
      }
    Ui.Move(slide, TranslateTransform.YProperty, -scroll, snap ? 0 : 220);
    Paint();
  }
  public override Size Pull { get { return new Size(0, (TH + GapY) * .7); } }
  public override void Wheel(int d) {
    if (list.Count == 0) return;
    double rowH = TH + GapY, max = Math.Max(0, ((list.Count - 1) / cols + 1) * rowH - ViewH + 24);
    // Everything is on the screen, nothing to scroll: the wheel goes from game to game
    if (max == 0) { bar = -1; Go(sel - d); return; }
    wheeled = true;
    scroll = Math.Max(0, Math.Min(max, scroll - d * rowH * .7));
    Show(false);
  }
  public override bool Do(Act a) {
    if (a == Act.Search) { if (apps) Win.Push(Picker.ProgramsPage(Win)); else Find(); return true; }
    if (bar >= 0) {
      if (a == Act.Left) bar = Math.Max(0, bar - 1);
      else if (a == Act.Right) bar = Math.Min(chips.Count - 1, bar + 1);
      else if ((a == Act.Down || a == Act.Back) && list.Count > 0) bar = -1;
      else if (a == Act.Ok) { chipDo[bar](); return true; } else return a == Act.Down || a == Act.Back && Home_();
      Paint();
      return true;
    }
    if (list.Count == 0) return false;
    if (a == Act.Left) { if (sel % cols > 0) Go(sel - 1); return true; }
    if (a == Act.Right) { if (sel % cols < cols - 1 && sel < list.Count - 1) Go(sel + 1); return true; }
    if (a == Act.Up) { if (sel < cols) { bar = 0; Paint(); } else Go(sel - cols); return true; }
    if (a == Act.Down) { if (sel / cols < (list.Count - 1) / cols) Go(sel + cols); return true; }
    if (a == Act.PageUp || a == Act.PageDown) {
      int by = a == Act.PageUp ? -1 : 1;
      if (letters && Letter(list[sel].Title)[0] < 0x1100) {
        int to = Jump(list.Select(x => Letter(x.Title)).ToList(), sel, by);
        scroll = to / cols * (TH + GapY);      // the new letter is at the top
        Go(to);
        Win.Toast(Letter(list[sel].Title));
      } else Go(by < 0 ? Math.Max(sel % cols, sel - cols * 3) : sel + cols * 3);
      return true;
    }
    var g = list[sel];
    if (a == Act.Ok) { if (apps || Settings.Str("okAction") == "play") Win.Play(g); else Win.OpenGame(g); return true; }
    if (a == Act.Menu) { Menus.ForGame(Win, g); return true; }
    if (a == Act.Back) return Home_();
    return false;
  }
  // É stands among the E. Chinese, Japanese and Korean signs are too many to be steps: one group, and pages inside it
  public static string Letter(string title) {
    foreach (char c in title) if (char.IsLetterOrDigit(c)) {
      if (c >= 0x1100 && c < 0xFF00 && !(c >= 0x1E00 && c < 0x2000)) return "\u6587";
      return char.IsDigit(c) ? "0-9" : char.ToUpperInvariant(c.ToString().Normalize(System.Text.NormalizationForm.FormD)[0]).ToString();
    }
    return "#";
  }
  // Forward: the first game of the next letter. Back: the first one of this letter, then of the letter before
  public static int Jump(List<string> l, int at, int by) {
    int k = at;
    if (by > 0) { while (k < l.Count && l[k] == l[at]) k++; return k < l.Count ? k : l.Count - 1; }
    if (k > 0 && l[k - 1] != l[at]) k--;
    while (k > 0 && l[k - 1] == l[k]) k--;
    return k;
  }
  bool Home_() { if (find != "" || filter != "") { find = filter = ""; bar = -1; Fresh(); } else Win.GoTab("home"); return true; }
  public void Find() { Win.Show(Popup.Input(L.T("find.title"), find, s => { find = s; bar = -1; sel = 0; wheeled = false; Fresh(); })); }
  void Random() { if (list.Count == 0) return; bar = -1; Win.OpenGame(list[new Random().Next(list.Count)]); }
  void SortMenu() {
    Win.Show(Popup.Menu(L.T("sort.title"), new[] { "recent", "name", "time", "store" }.Select(s => new Entry {
      Text = L.T("sort." + s), Check = () => Settings.Str("sort") == s, Do = () => { Settings.Set("sort", s); Fresh(); }
    })));
  }
  static string FilterName(string f) {
    return f == "" ? L.T("filter.all") : f == "fav" ? L.T("filter.fav") : f == "new" ? L.T("filter.new")
        : f.StartsWith("tag:") ? f.Substring(4) : Stores.NameOf(f);
  }
  void FilterMenu() {
    var ids = new[] { "", "fav", "new" }.Concat(Library.Tags.Select(x => "tag:" + x))
        .Concat(Library.Games().Select(g => g.Store).Distinct()).ToList();
    var l = ids.Select(f => new Entry {
      Text = FilterName(f), Check = () => filter == f, Do = () => { filter = f; bar = -1; sel = 0; wheeled = false; Fresh(); }
    }).ToList();
    if (YakL.Away.Any && !Settings.Bool("demo"))
      l.Add(new Entry { Icon = "\uE896", Text = L.T("away.title"), Do = () => Win.Push(Away.Page(Win)) });
    Win.Show(Popup.Menu(L.T("filter.title"), l));
  }
}
}
