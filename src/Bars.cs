// The top menu, the hint line at the bottom, popup menus and the on-screen keyboard.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace YakL {

class TopBar : Canvas {
  readonly Win win;
  TextBlock clock;
  StackPanel right;
  DateTime chargeAt = DateTime.MinValue;
  static List<Charge> charges = new List<Charge>();
  static string soundIcon = "\uE7F5";
  bool busy;
  static int loading = -1, gifts;
  public TopBar(Win w) { win = w; Draw(); }
  // With the arrows or a controller: up from the page, then left and right, down returns
  readonly List<Border> spots = new List<Border>();
  readonly List<Action> does = new List<Action>();
  readonly List<string> tips = new List<string>();
  int at = -1, tabs;
  public bool On { get { return at >= 0; } }
  public string Voice { get { return On ? tips[at] : ""; } }
  public void Enter() {
    at = Math.Max(0, Array.IndexOf(win.TabIds, win.Tab));
    Mark();
    win.TopScreen.Dull(true);
    win.Hint();
  }
  public void Leave() {
    if (!On) return;
    at = -1;
    Mark();
    if (win.TopScreen != null) win.TopScreen.Dull(false);
    win.Hint();
  }
  public bool Do(Act a) {
    if (a == Act.Left) at = Math.Max(0, at - 1);
    else if (a == Act.Right) at = Math.Min(spots.Count - 1, at + 1);
    else if (a == Act.Down || a == Act.Back) { Leave(); return true; }
    else if (a == Act.Ok) { var d = does[at]; Leave(); d(); return true; }
    else if (a == Act.Up || a == Act.Menu) return true;
    else { Leave(); return false; }
    Mark();
    return true;
  }
  void Mark() {
    at = Math.Min(at, spots.Count - 1);
    for (int k = 0; k < spots.Count; k++) {
      var t = (TextBlock)spots[k].Child;
      spots[k].CornerRadius = new CornerRadius(k < tabs ? 12 : 24);
      spots[k].Background = k == at ? Theme.Accent : Brushes.Transparent;
      t.Foreground = k == at ? Theme.OnAccent : k < tabs && win.TabIds[k] == win.Tab ? Theme.Ink : Theme.Dim;
    }
  }
  void Spot(Border b, string tip, Action a) { spots.Add(b); tips.Add(tip); does.Add(a); }
  public void Draw() {
    Children.Clear(); double x = Win.Side - 16;
    spots.Clear();
    tips.Clear();
    does.Clear();
    tabs = win.TabIds.Length;
    foreach (string id in win.TabIds) {
      string me = id;
      bool on = me == win.Tab;
      var t = Ui.Say(L.T("tab." + me), 23, on ? Theme.Ink : Theme.Dim, on);
      var b = new Border { Child = t, Padding = new Thickness(16, 8, 16, 10), Background = Brushes.Transparent };
      Ui.Click(b, () => win.GoTab(me));
      Spot(b, L.T("tab." + me), () => win.GoTab(me));
      b.Measure(new Size(500, 80));
      Children.Add(Ui.At(b, x, 30));
      if (on)
        Children.Add(Ui.At(new Border {
          Width = b.DesiredSize.Width - 32, Height = 3, CornerRadius = new CornerRadius(2), Background = Theme.Accent
        }, x + 16, 78));
      x += b.DesiredSize.Width + 6;
    }
    right = new StackPanel { Orientation = Orientation.Horizontal, Height = 48 };
    Canvas.SetRight(right, Win.Side - 10);
    Canvas.SetTop(right, 28);
    Width = win.W;
    Children.Add(right);
    Fill();
    Tick();
  }
  void Button(string icon, string tip, Action a) {
    var i = Ui.Icon(icon, 20, Theme.Dim);
    var b = new Border {
      Child = i, Width = 48, Height = 48, CornerRadius = new CornerRadius(24), Background = Brushes.Transparent, ToolTip = tip
    };
    b.MouseEnter += (s, e) => { if (!On) b.Background = Theme.Hover; };
    b.MouseLeave += (s, e) => { if (!On) b.Background = Brushes.Transparent; };
    Ui.Click(b, a);
    Spot(b, tip, a);
    right.Children.Add(b);
  }
  void Fill() {
    right.Children.Clear();
    foreach (var l in new System.Collections.IList[] { spots, tips, does }) while (l.Count > tabs) l.RemoveAt(l.Count - 1);
    bool plug;
    int own = Mains.Level(out plug);
    if (own >= 0) Power(Mains.Icon(own), own, plug, L.T("pc.battery") + " " + own + "%");
    var p = Pads.Current;
    if (p != null && p.Battery >= 0) Power("\uE7FC", p.Battery, p.Charging, p.Name + (p.Approx ? " ≈" : " ") + p.Battery + "%");
    foreach (var c in charges.Take(2)) Power("\uE7F6", c.Level, false, c.Name + " " + c.Level + "%");
    if (loading >= 0) {
      Power("\uE896", loading, true, L.T("loads.title"));
      Ui.Click((FrameworkElement)right.Children[right.Children.Count - 1], () => win.Open(Loads.Page(win)));
    }
    if (gifts > 0 && Settings.Bool("gifts")) Button("\uF133", L.T("gifts.title") + ": " + gifts, () => win.Open(Gifts.Page(win)));
    if (Settings.Bool("dnd")) Button("\uE708", L.T("set.dnd"), () => Settings.Set("dnd", false));
    Button("\uE721", L.T("hint.search"), () => win.Do(Act.Search));
    Button(soundIcon, L.T("quick.sound"), () => Menus.Sound(win));
    Button("\uE713", L.T("settings"), () => { if (win.Pop == null) win.Push(new Setup(win, 0, 0)); });
    Button("\uE7E8", L.T("quick.exit"), () => Menus.Exit(win));
    clock = Ui.Say("", 22, Theme.Ink);
    clock.VerticalAlignment = VerticalAlignment.Center;
    clock.Margin = new Thickness(12, 0, 0, 2);
    right.Children.Add(clock);
    Mark();
  }
  void Power(string icon, int level, bool charging, string tip) {
    var s = new StackPanel {
      Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), ToolTip = tip, Background = Brushes.Transparent
    };
    var c = level <= 15 && !charging ? Theme.Bad : Theme.Dim;
    s.Children.Add(Ui.Icon(icon, 19, c));
    var t = Ui.Say(level + "%" + (charging && icon != "\uE896" ? " ⚡" : ""), 16, c);
    t.VerticalAlignment = VerticalAlignment.Center;
    t.Margin = new Thickness(7, 0, 0, 1);
    s.Children.Add(t);
    right.Children.Add(s);
  }
  public void Tick() {
    clock.Text = DateTime.Now.ToString(Settings.Bool("clock24") ? "HH:mm" : "h:mm tt",
        System.Globalization.CultureInfo.InvariantCulture);
    if (Ui.Still || busy || (DateTime.UtcNow - chargeAt).TotalSeconds < 30) return;
    busy = true;
    chargeAt = DateTime.UtcNow;
    Work.Run("status", () => {
      try {
        var l = Battery.Bluetooth().Concat(Battery.FromTool()).ToList();
        var on = Loads.Now().Where(x => !x.Paused).ToList();
        long all = on.Sum(x => x.All);
        int part = all <= 0 ? -1 : (int)(on.Sum(x => x.Got) * 100 / all), free = Gifts.Now().Count;
        string id = Audio.Default();
        var o = Audio.All().FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
        win.Later(() => {
          charges = l;
          loading = part;
          gifts = free;
          if (o != null) soundIcon = o.Icon;
          Fill();
          clock.Text = DateTime.Now.ToString(Settings.Bool("clock24") ? "HH:mm" : "h:mm tt",
              System.Globalization.CultureInfo.InvariantCulture);
        });
      } finally { busy = false; }
    });
  }
  public void Again() { chargeAt = DateTime.MinValue; Tick(); }
}

class HintBar : StackPanel {
  readonly Win win; public HintBar(Win w) { win = w; Orientation = Orientation.Horizontal; Height = 34; }
  public void Draw() {
    Children.Clear();
    if (!Settings.Bool("showHints")) return;
    var l = win.Pop != null ? win.Pop.Hints : win.TopScreen == null ? new string[0] : win.OnTop ? new[] { "Ok|hint.ok", "Back|hint.back" }
        : win.TopScreen.Hints;
    foreach (string h in l) {
      var p = h.Split('|');
      Act a = (Act)Enum.Parse(typeof(Act), p[0]);
      var s = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 28, 0) };
      s.Children.Add(Glyph(a, win.PadMode));
      var t = Ui.Say(L.T(p[1]), 17, Theme.Dim);
      t.VerticalAlignment = VerticalAlignment.Center;
      t.Margin = new Thickness(9, 0, 0, 1);
      s.Children.Add(t);
      Ui.Click(s, () => win.Do(a));
      Children.Add(s);
    }
  }
  // The picture of a button, for the pad in use or for the keyboard
  public static string Sign(Act a, string kind, bool swap) {
    if (swap && (a == Act.Ok || a == Act.Back)) a = a == Act.Ok ? Act.Back : Act.Ok;
    var order = new[] {
      Act.Ok, Act.Back, Act.Menu, Act.Search, Act.PrevTab, Act.NextTab, Act.Settings, Act.PageUp, Act.PageDown
    };
    int k = Array.IndexOf(order, a);
    if (k < 0) return "";
    var signs = kind == "ps" ? new[] {
      "✕", "○", "□", "△", "L1", "R1", "☰", "L2", "R2"
    } : kind == "nintendo" ? new[] {
      "B", "A", "Y", "X", "L", "R", "+", "ZL", "ZR"
    } : kind == "keys" ? new[] {
      "Enter", "Esc", "M", "F", "Q", "E", "F10", "PgUp", "PgDn"
    } : new[] { "A", "B", "X", "Y", "LB", "RB", "☰", "LT", "RT" };
    return signs[k];
  }
  public static FrameworkElement Glyph(Act a, bool pad) {
    string s = Sign(a, pad ? Pads.Glyphs : "keys", pad && Settings.Bool("padSwapOk"));
    var t = Ui.Say(s, s.Length > 1 ? 14 : 16, Theme.Ink, true);
    t.HorizontalAlignment = HorizontalAlignment.Center;
    t.VerticalAlignment = VerticalAlignment.Center;
    return new Border {
      Child = t, MinWidth = 30, Height = 30, Padding = new Thickness(s.Length > 1 ? 9 : 0, 0, s.Length > 1 ? 9 : 0, 1),
      CornerRadius = new CornerRadius(pad && s.Length == 1 ? 15 : 7), Background = Theme.Hover
    };
  }
}

class Entry {
  public string Icon = "", Text = "", Help = "", Key = "";      // Key: the setting behind it
  public Func<string> Value;
  public Func<bool> Check;
  public Action Do;
  public Action<int> Step;
  public bool Stay, Head, Extra, Loud;      // Extra: only among all settings. Loud: there anyway
}

// A panel over the page: a list of actions, a question, or a line of text to type
class Popup : Canvas {
  string title, text;
  TextBlock said;
  public string Text { set { text = value; } }
  public void Say(string s) { text = s; if (said != null) said.Text = s; }
  public List<Entry> Items;
  Action<string> typed;
  string start;
  int sel;
  readonly List<Border> rows = new List<Border>();
  StackPanel list;
  ScrollViewer roll;
  TextBox field;
  Win win;
  Border panel;
  Popup parent;
  const double PW = 520, ListH = 13 * 52;
  // on-screen keyboard
  readonly List<List<Border>> keyboard = new List<List<Border>>(); int kx, ky; bool cyr, big;
  public static Popup Menu(string title, IEnumerable<Entry> items, Popup back = null) {
    return new Popup { title = title, Items = items.ToList(), parent = back };
  }
  // safe: nothing can be lost, so "yes" is chosen at once
  public static Popup Ask(string title, string text, string yes, Action act, bool safe = false) {
    var p = new Popup { title = title, text = text };
    p.Items = new List<Entry> {
      new Entry { Text = yes, Do = act }, new Entry { Text = L.T(safe ? "close" : "cancel"), Do = () => { } }
    };
    p.sel = safe ? 0 : 1;
    return p;
  }
  public static Popup Input(string title, string value, Action<string> done) {
    return new Popup { title = title, start = value ?? "", typed = done, Items = new List<Entry>() };
  }
  public bool Typing { get { return field != null; } }
  public string Heading { get { return YakL.Voice.Join(title, text); } }
  // A letter of the keyboard on the screen. The line of text itself is read by the screen reader without help
  public string Voice {
    get {
      if (field != null) return win != null && win.PadMode && ky < keyboard.Count && kx < keyboard[ky].Count ? YakL.Voice.Words(keyboard[ky][kx]) : "";
      return sel >= 0 && sel < Items.Count ? YakL.Voice.Of(Items[sel], false) : "";
    }
  }
  public string[] Hints {
    get {
      // on a keyboard M and F are letters
      if (typed != null && win != null && !win.PadMode) return new[] { "Ok|hint.done", "Back|hint.cancel" };
      return typed != null ? new[] {
        "Ok|hint.ok", "Menu|hint.erase", "Search|hint.done", "Back|hint.cancel"
      } : new[] { "Ok|hint.ok", "Back|hint.back" };
    }
  }

  public void Build(Win w) {
    win = w;
    Children.Clear();
    var veil = new Border { Width = w.W + 2000, Height = 2900, Background = Theme.Bg, Opacity = .55 };
    Ui.Click(veil, () => Close());
    veil.Cursor = Cursors.Arrow;
    Children.Add(Ui.At(veil, -1000, -1000));
    var s = new StackPanel();
    double pw = typed != null ? 760 : PW, tw = pw - 64;      // the panel has its own margins
    if (title != "") {
      var t = Ui.Wrap(title, 24, Theme.Ink, tw);
      t.FontWeight = FontWeights.SemiBold;
      t.HorizontalAlignment = HorizontalAlignment.Left;
      t.Margin = new Thickness(18, 10, 18, 10);
      s.Children.Add(t);
    }
    if (text != null) {
      said = Ui.Wrap(text, 18, Theme.Dim, tw); said.Margin = new Thickness(18, 0, 18, 12); s.Children.Add(said);
    }
    if (typed != null) BuildTyping(s);
    list = new StackPanel();
    rows.Clear();
    foreach (var e in Items) list.Children.Add(Row(e));
    roll = new ScrollViewer {
      Content = list, MaxHeight = ListH, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false
    };
    s.Children.Add(roll);
    panel = new Border {
      Width = pw, Child = s, Background = Theme.Panel, CornerRadius = new CornerRadius(20), Padding = new Thickness(12)
    };
    panel.MouseLeftButtonUp += (o, e) => e.Handled = true;
    panel.Measure(new Size(pw, 860));
    Children.Add(Ui.At(panel, (w.W - pw) / 2, Math.Max(20, (Win.H - panel.DesiredSize.Height) / 2 - 10)));
    Paint();
    if (!Ui.Still) { panel.Opacity = 0; Ui.Move(panel, OpacityProperty, 1, 150); }
  }
  Border Row(Entry e) {
    var g = new Grid { Height = 52, Margin = new Thickness(18, 0, 18, 0) };
    var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    if (e.Icon != "") { var i = Ui.Icon(e.Icon, 19, Theme.Ink); i.Margin = new Thickness(0, 0, 16, 0); left.Children.Add(i); }
    var t = Ui.Say(e.Text, 20, Theme.Ink);
    t.MaxWidth = 330;
    left.Children.Add(t);
    g.Children.Add(left);
    var v = Ui.Say("", 18, Theme.Dim);
    v.HorizontalAlignment = HorizontalAlignment.Right;
    v.VerticalAlignment = VerticalAlignment.Center;
    v.MaxWidth = 210;
    g.Children.Add(v);
    var b = new Border { Child = g, CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Tag = v };
    rows.Add(b);
    int me = rows.Count - 1;
    Ui.Click(b, () => { sel = me; Paint(); Do(Act.Ok); }, () => { if (sel != me) { sel = me; Paint(); } });
    return b;
  }
  void Paint() {
    for (int k = 0; k < rows.Count; k++) {
      bool on = k == sel && typed == null;
      rows[k].Background = on ? Theme.Accent : Brushes.Transparent;
      var v = (TextBlock)rows[k].Tag;
      var e = Items[k];
      v.Text = e.Check != null ? (e.Check() ? "✓" : "") : e.Value != null ? e.Value() : "";
      v.Foreground = on ? Theme.OnAccent : Theme.Dim;
      foreach (var t in ((StackPanel)((Grid)rows[k].Child).Children[0]).Children.OfType<TextBlock>())
        t.Foreground = on ? Theme.OnAccent : Theme.Ink;
    }
    if (roll != null && rows.Count > 0) {
      double y = sel * 52;
      if (y < roll.VerticalOffset) roll.ScrollToVerticalOffset(y);
      else if (y + 52 > roll.VerticalOffset + ListH) roll.ScrollToVerticalOffset(y + 52 - ListH);
    }
    for (int y = 0; y < keyboard.Count; y++)
      for (int x = 0; x < keyboard[y].Count; x++) Ui.Light(keyboard[y][x], win.PadMode && y == ky && x == kx);
    for (int y = 0; y < keyboard.Count; y++)
      for (int x = 0; x < keyboard[y].Count; x++)
        if (!(win.PadMode && y == ky && x == kx)) keyboard[y][x].Background = Theme.Hover;
  }
  void Close() { var p = parent; win.ClosePop(); if (p != null) win.Show(p); }
  public void Do(Act a) {
    if (typed != null) { TypeDo(a); return; }
    if (a == Act.Back || a == Act.Settings) { Close(); return; }
    if (Items.Count == 0) return;
    var e = Items[sel];
    if (a == Act.Up) sel = (sel + Items.Count - 1) % Items.Count;
    else if (a == Act.Down) sel = (sel + 1) % Items.Count;
    else if ((a == Act.Left || a == Act.Right) && e.Step != null) e.Step(a == Act.Left ? -1 : 1);
    else if (a == Act.Ok && e.Do != null) { if (!e.Stay) win.ClosePop(); e.Do(); if (!e.Stay) return; }
    if (win.Pop == this) Paint();
  }

  // ---------- typing ----------
  void BuildTyping(StackPanel s) {
    field = new TextBox {
      Text = start, FontSize = 24, Background = Theme.Bg, Foreground = Theme.Ink, CaretBrush = Theme.Ink,
      BorderThickness = new Thickness(0), Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(10, 4, 10, 14),
      MaxLength = 200
    };
    s.Children.Add(field);
    field.CaretIndex = field.Text.Length;
    field.Loaded += (o, e) => { field.Focus(); field.CaretIndex = field.Text.Length; };
    cyr = Cyrillic(L.Code);
    // With a mouse or a finger: the same can be done without a keyboard on the table
    tools = new StackPanel {
      Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 10, 8)
    };
    var open = Ui.Pill("\uE765", "", 20);
    var done = Ui.Pill("", L.T("done"), 20);
    open.Background = done.Background = Theme.Hover;
    done.Margin = new Thickness(10, 0, 0, 0);
    Ui.Click(open, () => Board(true));
    Ui.Click(done, Finish);
    tools.Children.Add(open);
    tools.Children.Add(done);
    s.Children.Add(tools);
    keys_ = new StackPanel();
    s.Children.Add(keys_);
    Keys();
    Board(Ui.Still || win.PadMode);
  }
  StackPanel keys_, tools;
  public void Board(bool on) {
    keys_.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    tools.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
    // the panel grows downwards, so it moves up to stay in the middle
    if (panel == null) return;
    panel.Measure(new Size(panel.Width, 860));
    SetTop(panel, Math.Max(20, (Win.H - panel.DesiredSize.Height) / 2 - 10));
  }
  static bool Cyrillic(string lang) { return lang == "ru" || lang == "uk"; }
  // The rows of letters: Latin ones with what a game may want in its options, and the letters of the chosen language
  public static string[] Letters(string lang, bool cyr) {
    if (cyr)
      return lang == "uk" ? new[] { "1234567890", "йцукенгшщзхї", "фівапролджєґ", "ячсмитьбю-.'" }
          : new[] { "1234567890", "йцукенгшщзхъ", "фывапролджэё", "ячсмитьбю-.:" };
    string own = lang == "de" ? "äöüß" : lang == "fr" ? "éèêëàâçùûîïô" : lang == "es" ? "ñáéíóúü¿¡" : lang == "pt" ? "ãõáàâéêíóôúç"
        : lang == "pl" ? "ąćęłńóśźż" : "";
    var l = new List<string> { "1234567890", "qwertyuiop'", "asdfghjkl-_", "zxcvbnm.:/=+" };
    if (own != "") l.Add(own);
    return l.ToArray();
  }
  void Keys() {
    keys_.Children.Clear();
    keyboard.Clear();
    foreach (string line in Letters(L.Code, cyr).Concat(new[] { "" })) {
      var row = new StackPanel {
        Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 7)
      };
      var l = new List<Border>();
      if (line != "") foreach (char c in big ? line.ToUpperInvariant() : line) Key(row, l, c.ToString(), 50, () => Letter(c));
      else {
        Key(row, l, big ? "⬆" : "⇧", 70, () => { big = !big; Keys(); Paint(); });
        if (Cyrillic(L.Code)) Key(row, l, cyr ? "ABC" : "АБВ", 90, () => { cyr = !cyr; Keys(); Paint(); });
        Key(row, l, L.T("key.space"), 240, () => Put(" "));
        Key(row, l, "⌫", 90, Erase);
        Key(row, l, L.T("done"), 150, Finish);
      }
      keyboard.Add(l);
      keys_.Children.Add(row);
    }
  }
  void Key(StackPanel row, List<Border> l, string text, double w, Action a) {
    var b = Ui.Pill("", text, 20);
    b.Width = w;
    b.Height = 50;
    b.Padding = new Thickness(0);
    b.CornerRadius = new CornerRadius(9);
    b.Margin = new Thickness(3, 0, 3, 0);
    b.Background = Theme.Hover;
    b.Tag = a;
    Ui.Click(b, a);
    l.Add(b);
    row.Children.Add(b);
  }
  // One big letter, then small ones again
  void Letter(char c) { Put(c.ToString()); if (big && char.IsLetter(c)) { big = false; Keys(); Paint(); } }
  void Put(string s) {
    if (field.Text.Length - field.SelectionLength + s.Length > field.MaxLength) return;
    int at = field.SelectionStart;
    field.Text = field.Text.Remove(at, field.SelectionLength).Insert(at, s);
    field.CaretIndex = at + s.Length;
  }
  void Erase() {
    int at = field.SelectionStart, n = field.SelectionLength;
    if (n == 0 && at > 0) { n = at > 1 && char.IsLowSurrogate(field.Text[at - 1]) ? 2 : 1; at -= n; }
    if (n == 0) return;
    field.Text = field.Text.Remove(at, n);
    field.CaretIndex = at;
  }
  void Finish() { string v = field.Text.Trim(); win.ClosePop(); typed(v); }
  void TypeDo(Act a) {
    if (a == Act.Back) { win.ClosePop(); return; }
    if (!win.PadMode) { if (a == Act.Ok) Finish(); return; }
    if (keys_.Visibility != Visibility.Visible) Board(true);
    if (a == Act.Search || a == Act.Settings) { Finish(); return; }
    if (a == Act.Menu) { Erase(); return; }
    if (a == Act.Ok) { ((Action)keyboard[ky][kx].Tag)(); return; }
    int n = keyboard.Count;
    if (a == Act.Up || a == Act.Down) {
      double part = keyboard[ky].Count < 2 ? 0 : (double)kx / (keyboard[ky].Count - 1);
      ky = (ky + (a == Act.Up ? n - 1 : 1)) % n;
      kx = (int)Math.Round(part * (keyboard[ky].Count - 1));
    }
    if (a == Act.Left) kx = (kx + keyboard[ky].Count - 1) % keyboard[ky].Count;
    if (a == Act.Right) kx = (kx + 1) % keyboard[ky].Count;
    Paint();
  }
  // Waiting for a raw button: used when buttons are being reassigned
  public Action<string, uint> RawWait;
  uint rawWas = uint.MaxValue;
  public void PadLive() {
    if (RawWait == null) return;
    uint r = Pads.RawButtons;
    if (rawWas == uint.MaxValue) { if (r == 0) rawWas = 0; return; }
    if (r != 0 && rawWas == 0) RawWait(Pads.RawKey, r);
    rawWas = r;
  }
}
}
