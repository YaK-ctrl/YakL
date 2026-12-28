// The page of one game: play, description, screenshots, news. And the full-screen screenshot viewer.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YakL {

class GamePage : Screen {
  Game g;
  readonly Canvas roll = new Canvas();
  readonly TranslateTransform slide = new TranslateTransform();
  readonly List<Border> buttons = new List<Border>();
  readonly List<Action> acts = new List<Action>();
  readonly List<Border> shots = new List<Border>(), news = new List<Border>();
  List<string> pictures = new List<string>();
  List<NewsItem> items = new List<NewsItem>();
  Facts facts;
  List<Feat> feats;
  long size;
  int zone, btn, shot, line, ask;
  // The chosen button by its name: others appear beside it while the page is open ("Close the game", achievements)
  string chosen = "play";
  bool wheeled;      // scrolled with the wheel or a finger: the page stays there when something new arrives
  public string Chosen { get { return chosen; } }
  public override string Heading { get { return g.Title; } }
  public override string Voice { get { return btn < buttons.Count ? YakL.Voice.Words(buttons[btn]) : ""; } }
  double shotsY, newsY, bottom;
  readonly TranslateTransform shotSlide = new TranslateTransform();
  public GamePage(Win w, Game game) : base(w) { g = game; roll.RenderTransform = slide; }
  public override string[] Hints {
    get {
      return zone == 0 ? new[] { "Ok|hint.ok", "Menu|hint.menu", "Back|hint.back" } : new[] { "Ok|hint.open", "Back|hint.back" };
    }
  }
  public override void Open() {
    Win.Back.Show(g);
    Win.Back.Strength(zone == 0 ? 1 : .3);
    // All that was loaded earlier is on the page from the first moment
    if (g.Store != "demo") {
      facts = facts ?? Online.Peek(g);
      if (pictures.Count == 0 && facts != null) pictures = facts.Shots;
      if (items.Count == 0) items = Online.PeekNews(g);
      if (pace == 0) pace = Online.PeekPace(g);
      if (mark == null) mark = Online.PeekMark(g);
      if (addons == 0) addons = Addons.PeekCount(g);
    }
    ask++;      // before drawing: the pictures of this page belong to this number
    Draw();
    Load();
    Music.Says = s => { sings = s; Sings(); Win.Back.Hear(); };
    Sing();
    Win.Back.Sound(true);
  }
  public override void Leave() { ask++; Music.Stop(); Music.Says = null; Win.Back.Sound(false); }
  // Also when the launcher comes back to the screen with this page open
  public void Sing() { Music.Play(g); }
  string sings = "";
  readonly TextBlock tune = Ui.Say("", 16, Theme.Dim);
  void Sings() { if (sings != "") tune.Text = "♪   " + sings; Ui.Move(tune, OpacityProperty, sings == "" ? 0 : 1, 400); }
  Versions.Said newer;
  // Pictures that are already shown are not read again when the page gets something new
  readonly Dictionary<string, Brush> ready = new Dictionary<string, Brush>();
  // What comes later appears softly
  readonly HashSet<string> seen = new HashSet<string>();
  bool drawn;
  int pace;      // minutes people usually play it
  Marks mark;
  int addons;
  void Soft(string key, FrameworkElement e) {
    if (!seen.Add(key) || !drawn) return;
    e.Opacity = 0;
    Ui.Move(e, OpacityProperty, 1, 350);
  }
  public override void Fresh() {
    Library.Games();      // finds the copies of the game again
    var now = Library.Find(g.Id); if (now == null) { Win.Back_(); return; } g = now; Draw(); Win.Back.Refresh();
  }

  void Load() {
    int me = ask;
    if (g.Store == "demo") return;
    Action go = () => {
      var a = Feats.Of(g); if (a != null) Win.Later(() => { if (me == ask) { feats = a; Draw(); } });
      var f = Online.Of(g);
      Func<Facts, string> look = x => x == null ? "" : x.About + "|" + x.Genres + "|" + x.Released + "|" + x.Score;
      if (f != null) Win.Later(() => { if (me != ask) return; bool same = look(f) == look(facts); facts = f; if (!same) Draw(); });
      var own = OwnShots(g);
      var l = own.Concat(f == null ? new List<string>() : f.Shots).ToList();
      if (l.Count > 0) Win.Later(() => { if (me == ask && !l.SequenceEqual(pictures)) { pictures = l; Draw(); } });
      if (me != ask) return;
      int often = Online.Pace(g);
      var said = Online.Mark(g);
      int more = Addons.Of(g).Count;
      Win.Later(() => {
        if (me != ask) return;
        bool same = (often == 0 || often == pace) && more == addons
            && (said == null || mark != null && mark.Word == said.Word && mark.Percent == said.Percent && mark.Count == said.Count);
        if (same) return;
        if (often > 0) pace = often;
        mark = said ?? mark;
        addons = more;
        Draw();
      });
      var n = Online.News(g);
      Func<List<NewsItem>, string> titles = x => string.Join("|", x.Select(q => q.Title + q.Body.Length));
      if (n.Count > 0) Win.Later(() => { if (me == ask && titles(n) != titles(items)) { items = n; Draw(); } });
      var v = Versions.About(g, n);
      if (v != null) Win.Later(() => { if (me == ask && (newer == null || newer.Key != v.Key || newer.A != v.A)) { newer = v; Draw(); } });
      long b = Disk.Of(g, () => me != ask);
      if (b > 0) Win.Later(() => { if (me == ask) { size = b; Draw(); } });
    };
    if (!Ui.Still) Work.Run("page", go);
  }
  // Screenshots the player took: with Steam, with Windows Game Bar (Videos\Captures) and with NVIDIA (Videos\<game>)
  public static List<string> OwnShots(Game g, string videos = null) {
    var r = new List<string>();
    videos = videos ?? Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
    try {
      if (g.Store == "steam")
        foreach (string u in SteamStore.Users()) {
          string d = Path.Combine(u, @"760\remote", g.SteamId, "screenshots");
          if (Directory.Exists(d)) r.AddRange(Directory.GetFiles(d, "*.jpg"));
        }
      string bar = Path.Combine(videos, "Captures"), own = Text.Norm(g.Title);
      if (videos == "" || own.Length < 3) return r;
      if (Directory.Exists(bar))
        r.AddRange(Directory.GetFiles(bar, "*.png").Where(f => {
          // "Game name 2026-01-31 20-15-10.png"
          string n = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(f), @"\s\d{1,4}[-_. ]\d.*$",
              "");
          return Text.Norm(n) == own;
        }));
      if (Directory.Exists(videos))
        foreach (string d in Directory.GetDirectories(videos))
          if (Text.Norm(Path.GetFileName(d)) == own) r.AddRange(Directory.GetFiles(d, "*.png"));
    } catch (Exception e) { Log.Error("own screenshots", e); }
    return r.OrderByDescending(File.GetLastWriteTimeUtc).Take(12).ToList();
  }
  void Draw() {
    Children.Clear();
    roll.Children.Clear();
    buttons.Clear();
    acts.Clear();
    shots.Clear();
    news.Clear();
    Children.Add(Outside());
    Children.Add(roll);
    Children.Add(Ui.At(Backdrop.Foot(Win.W), 0, 790));
    double y = 300, w = Win.W - Win.Side * 2;
    var logo = Pictures.Logo(g);
    if (logo != null) {
      var i = new Image { Source = logo, MaxWidth = 520, MaxHeight = 190, Stretch = Stretch.Uniform };
      Ui.Halo(i);
      i.Measure(new Size(520, 190));
      roll.Children.Add(Ui.At(i, Win.Side, y - i.DesiredSize.Height));
    } else {
      var t = Ui.Wrap(g.Title, 58, Theme.Ink, Math.Min(w, 1050));
      t.FontWeight = FontWeights.SemiBold;
      t.LineHeight = 66;
      t.MaxHeight = 134;
      t.Measure(new Size(1050, 134));
      roll.Children.Add(Ui.At(t, Win.Side, y - t.DesiredSize.Height));
    }
    y += 22;
    roll.Children.Add(Ui.At(Ui.Say(Home.Meta(g), 19, Theme.Dim), Win.Side, y));
    tune.Width = Math.Min(560, w / 2);
    tune.TextAlignment = TextAlignment.Right;
    tune.IsHitTestVisible = false;
    if (sings == "") tune.Opacity = 0;
    roll.Children.Add(Ui.At(tune, Win.W - Win.Side - tune.Width, y + 2));
    y += 46;
    bool running = Runner.Now != null && Runner.Now.Id == g.Id;
    double x = Win.Side;
    Button("play", ref x, y, running ? "\uE8A7" : "\uE768", L.T(running ? "game.return" : "game.play"), () => {
      if (buttons.Count > 0) Ui.Bump(buttons[0]);
      Win.Play(g);
    });
    if (running) Button("close", ref x, y, "\uE711", L.T("game.close"), () => { if (!Runner.Close(g)) Win.Toast(L.T("game.noclose")); });
    Button("fav", ref x, y, g.Fav ? "\uE735" : "\uE734", L.T(g.Fav ? "game.unfav" : "game.fav"),
        () => { g.Fav = !g.Fav; Library.Keep(g); });
    Button("menu", ref x, y, "\uE712", L.T("hint.menu"), () => Menus.ForGame(Win, g));
    if (Mods.Warn(g) != null) Button("mods", ref x, y, "\uE7BA", L.T("mods.title"), () => Mods.Menu(Win, g));
    // The last one: it comes a little later and must not move the others
    if (feats != null) {
      Button("feats", ref x, y, "\uEB95", L.T("feats.count", feats.Count(f => f.Done), feats.Count), () => Win.Push(Feats.Page(Win, g)));
      Soft("feats", buttons[buttons.Count - 1]);
    }
    if (addons > 0) {
      Button("dlc", ref x, y, "\uE74C", L.T("dlc.count", addons), () => Win.Push(Addons.Page(Win, g)));
      Soft("dlc", buttons[buttons.Count - 1]);
    }
    btn = Math.Max(0, buttons.FindIndex(b => (string)b.Tag == chosen));
    y += 90;
    string about = g.Store == "demo" ? L.T(g.WorkDir) : facts == null ? "" : facts.About;
    if (about != "") {
      var t = Ui.Wrap(about, 21, Theme.Ink, Math.Min(w, 900));
      Soft("about", t);
      t.Measure(new Size(900, 900));
      roll.Children.Add(Ui.At(t, Win.Side, y));
      y += t.DesiredSize.Height + 22;
    }
    if (facts != null || size > 0) {
      var l = new List<string>();
      if (facts != null)
        l.AddRange(new[] {
          facts.Genres, facts.Developer, facts.Released, facts.Score == "" ? "" : "Metacritic " + facts.Score
        }.Where(v => v != ""));
      if (size > 0) l.Add(Disk.Say(size));

      var t = Ui.Say(string.Join("   ·   ", l), 17, Theme.Dim);
      t.MaxWidth = w;
      roll.Children.Add(Ui.At(t, Win.Side, y));
      y += 44;
    }
    // The voice of the players
    if (mark != null || pace > 0) {
      var l = new List<string>();
      if (mark != null) l.Add(L.T("page.mark", mark.Word, mark.Percent, mark.Count.ToString("N0", L.Culture)));
      if (pace > 0) l.Add(L.T("page.pace", L.Hours(pace * 60L)));
      var t = Ui.Say(string.Join("   ·   ", l), 17, Theme.Dim);
      t.MaxWidth = w;
      Soft("people", t);
      if (facts != null || size > 0) y -= 16;
      roll.Children.Add(Ui.At(t, Win.Side, y));
      y += 44;
    }
    if (newer != null) {
      var t = Ui.Say(L.T(newer.Key, newer.A, newer.B), 17, newer.Up ? Theme.Accent : Theme.Dim);
      t.MaxWidth = w;
      Soft("version", t);
      if (facts != null || size > 0 || mark != null || pace > 0) y -= 16;
      roll.Children.Add(Ui.At(t, Win.Side, y));
      y += 44;
    }
    shotsY = y;
    if (pictures.Count > 0) {
      roll.Children.Add(Ui.At(Ui.Say(L.T("page.shots"), 24, Theme.Ink, true), Win.Side, y));
      y += 48;
      var strip = new Canvas { RenderTransform = shotSlide };
      Soft("shots", strip);
      const double sw = 356, sh = 200;
      for (int k = 0; k < pictures.Count; k++) {
        int me = k;
        string p = pictures[k];
        var b = new Border {
          Width = sw, Height = sh, CornerRadius = new CornerRadius(10), Background = Theme.Panel, BorderBrush = Theme.Accent
        };
        Ui.Click(b, () => { Zone(1); shot = me; Do(Act.Ok); });
        shots.Add(b);
        strip.Children.Add(Ui.At(b, k * (sw + 18), 0));
        int ticket = ask;
        Brush had;
        if (ready.TryGetValue(p, out had)) { b.Background = had; continue; }
        Loader.Ask(Win.Dispatcher, () => ticket == ask, () => Pictures.Load(Pictures.Web(p, true), 300), i => {
          if (i != null) { var q = new ImageBrush(i) { Stretch = Stretch.UniformToFill }; q.Freeze(); b.Background = ready[p] = q; }
        }, true);
      }
      roll.Children.Add(Ui.At(strip, Win.Side, y));
      y += sh + 44;
    }
    newsY = y; if (items.Count > 0) {
      roll.Children.Add(Ui.At(Ui.Say(L.T("page.news"), 24, Theme.Ink, true), Win.Side, y));
      y += 48;
      for (int k = 0; k < items.Count; k++) {
        int me = k;
        var n = items[k];
        var s = new StackPanel { Margin = new Thickness(22, 14, 22, 16) };
        s.Children.Add(Ui.Say(n.Title, 20, Theme.Ink, true));
        var d = Ui.Say(L.Date(n.Date, true), 15, Theme.Dim);
        d.Margin = new Thickness(0, 3, 0, 6);
        s.Children.Add(d);
        var t = Ui.Wrap(n.Body.Replace("\n", " "), 17, Theme.Dim, Math.Min(w, 1050) - 50);
        Ui.Lines(t, 2);
        s.Children.Add(t);
        var b = new Border {
          Child = s, Width = Math.Min(w, 1050), CornerRadius = new CornerRadius(14), Background = Theme.Panel,
          BorderThickness = new Thickness(3), BorderBrush = Theme.Panel
        };
        Ui.Click(b, () => { Zone(2); line = me; Do(Act.Ok); });
        b.Measure(new Size(1060, 400));
        news.Add(b);
        b.Tag = y;
        Soft("news" + k, b);
        roll.Children.Add(Ui.At(b, Win.Side, y));
        y += b.DesiredSize.Height + 12;
      }
    }
    bottom = y; if (zone == 1 && shots.Count == 0 || zone == 2 && news.Count == 0) zone = 0; Paint(true);
    drawn = true;
  }
  void Button(string key, ref double x, double y, string icon, string text, Action a) {
    var b = Ui.Pill(icon, text, 21);
    b.Tag = key;
    int me = buttons.Count;
    buttons.Add(b);
    acts.Add(a);
    Ui.Click(b, () => { btn = me; a(); }, () => { if (zone != 0 || btn != me) { zone = 0; btn = me; Paint(); } });
    b.Measure(new Size(700, 90));
    roll.Children.Add(Ui.At(b, x, y));
    x += b.DesiredSize.Width + 12;
  }
  void Zone(int z) { if (zone == z) return; zone = z; Win.Hint(); }
  void Paint(bool snap = false) {
    btn = Math.Min(btn, buttons.Count - 1);
    chosen = (string)buttons[btn].Tag;
    shot = Math.Min(shot, Math.Max(0, shots.Count - 1));
    line = Math.Min(line, Math.Max(0, news.Count - 1));
    for (int k = 0; k < buttons.Count; k++) Ui.Light(buttons[k], zone == 0 && k == btn);
    for (int k = 0; k < shots.Count; k++) shots[k].BorderThickness = new Thickness(zone == 1 && k == shot ? 4 : 0);
    for (int k = 0; k < news.Count; k++) news[k].BorderBrush = zone == 2 && k == line ? Theme.Accent : Theme.Panel;
    double y = zone == 0 ? 0 : zone == 1 ? shotsY - 160 : (double)news[line].Tag - 260;
    if (snap && wheeled) y = at; else wheeled = false;
    y = Math.Max(0, Math.Min(y, Math.Max(0, bottom - 830)));
    at = y;
    Ui.Move(slide, TranslateTransform.YProperty, -y, snap ? 0 : 280);
    double x = Math.Max(0, Math.Min(shot * 374 - 374, shots.Count * 374 - (Win.W - Win.Side * 2)));
    Ui.Move(shotSlide, TranslateTransform.XProperty, -Math.Max(0, x), snap ? 0 : 240);
    Win.Back.Strength(y < 60 ? 1 : .28);
  }
  double at;
  public override Size Pull { get { return new Size(0, 130); } }
  public override void Wheel(int d) {
    wheeled = true;
    at = Math.Max(0, Math.Min(Math.Max(0, bottom - 830), at - d * 130));
    Ui.Move(slide, TranslateTransform.YProperty, -at, 200);
    Win.Back.Strength(at < 60 ? 1 : .28);
  }
  public override bool Do(Act a) {
    if (a == Act.Back) { if (zone != 0) { Zone(0); Paint(); return true; } return false; }
    if (a == Act.Menu) { Menus.ForGame(Win, g); return true; }
    if (a == Act.Left || a == Act.Right) {
      int d = a == Act.Left ? -1 : 1;
      if (zone == 0) btn = Math.Max(0, Math.Min(buttons.Count - 1, btn + d));
      if (zone == 1) shot = Math.Max(0, Math.Min(shots.Count - 1, shot + d));
      Paint();
      return true;
    }
    if (a == Act.Down) {
      if (zone == 2) line = Math.Min(news.Count - 1, line + 1);
      else if (zone == 0 && shots.Count > 0) Zone(1);
      else if (news.Count > 0) Zone(2);
      Paint();
      return true;
    }
    if (a == Act.Up) {
      if (zone == 2 && line > 0) line--; else if (zone == 2 && shots.Count > 0) Zone(1); else Zone(0); Paint(); return true;
    }
    if (a == Act.Ok) {
      if (zone == 0) acts[btn]();
      else if (zone == 1) Win.Push(new Viewer(Win, pictures, shot));
      else Win.Push(new Reader(Win, items[line]));
      return true;
    }
    return a == Act.Search;
  }
}

class Viewer : Screen {
  readonly List<string> l;
  int k;
  int ask;
  readonly Image pic = new Image { Stretch = Stretch.Uniform };
  readonly Game own;      // the pictures are the user's own screenshots of this game
  readonly TextBlock says = Ui.Say("", 17, Brushes.White);
  public Viewer(Win w, List<string> pictures, int from, Game own = null) : base(w) { l = pictures; k = from; this.own = own; }
  public override string[] Hints {
    get { return own == null ? new[] { "Back|hint.back" } : new[] { "Menu|hint.menu", "Back|hint.back" }; }
  }
  public override void Open() {
    Children.Clear();
    Children.Add(Ui.At(new Border { Width = 6000, Height = 4000, Background = Brushes.Black }, -2000, -1500));
    pic.Width = Win.W;
    pic.Height = Win.H;
    Children.Add(pic);
    Ui.Click(pic, () => Win.Do(Act.Right));
    // the hints stay readable on a bright picture
    Children.Add(Ui.At(new Border {
      Width = Win.W, Height = 110, IsHitTestVisible = false,
      Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(235, 0, 0, 0), 90)
    }, 0, Win.H - 110));
    if (own != null)
      Children.Add(Ui.At(new Border {
        Background = new SolidColorBrush(Color.FromArgb(225, 0, 0, 0)), CornerRadius = new CornerRadius(10),
        Padding = new Thickness(14, 6, 14, 8), Child = says
      }, 36, 32));
    Go();
  }
  public override Size Pull { get { return new Size(700, 0); } }
  public override void Leave() { ask++; }
  void Go() {
    int me = ++ask;
    string p = l[k];
    if (own != null) says.Text = (k + 1) + " / " + l.Count + "   ·   " + L.Date(File.GetLastWriteTime(p), true);
    Loader.Ask(Win.Dispatcher, () => me == ask, () => Pictures.Load(Pictures.Web(p, false), 1440),
        b => { if (b != null) pic.Source = b; });
  }
  public override bool Do(Act a) {
    if (a == Act.Left || a == Act.Right || a == Act.Up || a == Act.Down) {
      k = (k + l.Count + (a == Act.Left || a == Act.Up ? -1 : 1)) % l.Count; Go(); return true;
    }
    if (a == Act.Ok) { Win.Back_(); return true; }
    if (a == Act.Menu && own != null) Shots.Menu(Win, own, l[k]);
    return a != Act.Back;
  }
}

class Reader : Screen {
  readonly NewsItem n;
  readonly TranslateTransform slide = new TranslateTransform();
  double at, max;
  int ask;
  public override void Leave() { ask++; }
  public Reader(Win w, NewsItem item) : base(w) { n = item; }
  public override string[] Hints { get { return new[] { "Ok|hint.browser", "Back|hint.back" }; } }
  public override void Open() {
    Win.Back.Strength(.16);
    string full = n.Full == "" ? n.Body : n.Full;
    if (Ui.Still || !Tongue.On || !Tongue.Need(full, L.Code)) { Draw(full, false); return; }
    // Translated earlier: at once. Otherwise the original stands until the translation comes
    string had = Tongue.Long(full, false);
    Draw(had ?? full, had != null);
    if (had != null) return;
    int me = ++ask;
    Work.Run("translate", () => {
      string t = Tongue.Long(full, true);
      Win.Later(() => {
        if (me != ask) return;
        if (t != null) Draw(t, true); else if (Tongue.Busy) Win.Toast(L.T("news.busy"));
      });
    });
  }
  void Draw(string text, bool foreign) {
    Children.Clear();
    Children.Add(Outside());
    double w = Math.Min(980, Win.W - Win.Side * 2);
    var s = new StackPanel { Width = w, RenderTransform = slide };
    var t = Ui.Wrap(n.Title, 36, Theme.Ink, w);
    t.FontWeight = FontWeights.SemiBold;
    s.Children.Add(t);
    var d = Ui.Say(L.Date(n.Date, true) + (foreign ? "   ·   " + L.T("news.auto") : ""), 18, Theme.Dim);
    d.Margin = new Thickness(0, 10, 0, 26);
    s.Children.Add(d);
    // "# " a heading, "• " a point, everything else is a paragraph
    foreach (string p in text.Split('\n').Select(x => x.Trim()).Where(x => x != "")) {
      bool head = p.StartsWith("# "), dot = p.StartsWith("• ");
      string says = head || dot ? p.Substring(2).Trim() : p;
      if (says == "") continue;
      var b = Ui.Wrap(says, head ? 26 : 20, Theme.Ink, dot ? w - 34 : w);
      if (head) { b.FontWeight = FontWeights.SemiBold; b.Margin = new Thickness(0, 22, 0, 10); s.Children.Add(b); continue; }
      if (!dot) { b.Margin = new Thickness(0, 0, 0, 12); s.Children.Add(b); continue; }
      var g = new Grid { Margin = new Thickness(6, 0, 0, 9) };
      var mark = Ui.Say("•", 20, Theme.Accent);
      mark.HorizontalAlignment = HorizontalAlignment.Left;
      mark.VerticalAlignment = VerticalAlignment.Top;
      b.HorizontalAlignment = HorizontalAlignment.Left;
      b.Margin = new Thickness(28, 0, 0, 0);
      g.Children.Add(mark);
      g.Children.Add(b);
      s.Children.Add(g);
    }
    s.Measure(new Size(w, 20000));
    max = Math.Max(0, s.DesiredSize.Height - 700);
    at = Math.Min(at, max);
    slide.BeginAnimation(TranslateTransform.YProperty, null);
    slide.Y = -at;
    var c = new Canvas { Width = Win.W, Height = 830, ClipToBounds = true };
    c.Children.Add(Ui.At(s, (Win.W - w) / 2, 80));
    Children.Add(c);
  }
  public override bool Do(Act a) {
    if (a == Act.Up || a == Act.Down || a == Act.PageUp || a == Act.PageDown) {
      at = Math.Max(0, Math.Min(max, at + (a == Act.Down ? 110 : a == Act.Up ? -110 : a == Act.PageDown ? 600 : -600)));
      Ui.Move(slide, TranslateTransform.YProperty, -at, 200);
      return true;
    }
    if (a == Act.Ok) { Runner.Web(n.Url); return true; }
    return a != Act.Back;
  }
}
}
