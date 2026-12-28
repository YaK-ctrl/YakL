// Colours and small building blocks of the interface.
// Own theme: a JSON file in the "themes" folder next to settings.json, see docs/THEMES.md
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace YakL {

class ThemeSet { public string Id, Name; public Color Bg, Panel, Hover, Ink, Dim, Accent; }

static class Theme {
  public static Brush Bg, Panel, Hover, Ink, Dim, Accent, OnAccent, Good, Bad; public static Color BgColor, AccentColor;
  static ThemeSet S(string id, string bg, string panel, string hover, string ink, string dim, string accent) {
    return new ThemeSet {
      Id = id, Name = "", Bg = C(bg), Panel = C(panel), Hover = C(hover), Ink = C(ink), Dim = C(dim), Accent = C(accent)
    };
  }
  static readonly ThemeSet[] BuiltIn = {
    S("graphite", "#0E0F11", "#1B1D20", "#30343A", "#F2F2F0", "#A2A6AC", "#F2F2F0"),
    S("black", "#000000", "#121212", "#262626", "#F0F0F0", "#989898", "#F0F0F0"),
    S("ocean", "#081420", "#10253A", "#1D3F5F", "#EDF5FB", "#96AEC2", "#4DB5FF"),
    S("plum", "#150C1C", "#261732", "#41285A", "#F6EFFA", "#B4A0C2", "#C98BFF"),
    S("forest", "#0B1410", "#15261E", "#264536", "#EEF6F1", "#9BB3A6", "#5FD79A"),
    S("ember", "#170D0A", "#2A1813", "#4A2A20", "#FAF1ED", "#C0A59B", "#FF8A5B"),
    S("paper", "#F1EFEA", "#FFFFFF", "#DAD6CC", "#1B1B1A", "#5C5B57", "#B5472F") };
  public static readonly string[] Accents = { "", "game", "#4DB5FF", "#5FD79A", "#FFC857", "#FF8A5B", "#FF6B81", "#C98BFF", "#FFFFFF" };
  public static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }
  public static bool TryColor(string s, out Color c) {
    c = Colors.Black;
    try {
      if (!System.Text.RegularExpressions.Regex.IsMatch(s ?? "", "^#[0-9A-Fa-f]{6}$")) return false; c = C(s); return true;
    } catch { return false; }
  }
  static Brush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
  public static double Light(Color c) { return (.299 * c.R + .587 * c.G + .114 * c.B) / 255; }
  public static bool IsLight { get { return Light(BgColor) > .5; } }

  public static List<ThemeSet> All {
    get {
      var r = BuiltIn.ToList(); string dir = Paths.In("themes"); if (!Directory.Exists(dir)) return r;
      foreach (string f in Directory.GetFiles(dir, "*.json"))
        try {
          var t = FromJson(File.ReadAllText(f, Encoding.UTF8), Path.GetFileNameWithoutExtension(f)); if (t != null) r.Add(t);
        } catch (Exception e) { Log.Error("theme " + Path.GetFileName(f), e); }
      return r;
    }
  }
  // Missing or wrong colours are taken from the default theme
  public static ThemeSet FromJson(string json, string file) {
    object d = J.Parse(json);
    if (!(d is IDictionary<string, object>)) return null;
    var g = BuiltIn[0];
    Func<string, Color, Color> c = (k, was) => { Color x; return TryColor(J.Str(d, k), out x) ? x : was; };
    string n = J.Str(d, "name");
    return new ThemeSet {
      Id = "file:" + file, Name = n == "" ? file : n, Bg = c("background", g.Bg), Panel = c("panel", g.Panel),
      Hover = c("hover", g.Hover), Ink = c("text", g.Ink), Dim = c("muted", g.Dim), Accent = c("accent", g.Accent)
    };
  }
  static Color usual;
  static Color Over(Color a) { return Light(a) > .55 ? C("#141414") : Colors.White; }
  public static void Follow(Color? c) {
    AccentColor = c ?? usual;
    Glide(Accent, AccentColor);
    Glide(OnAccent, Over(AccentColor));
  }
  static void Glide(Brush b, Color to) {
    if (b.IsFrozen) return;
    if (Ui.Moving) { b.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, TimeSpan.FromMilliseconds(260))); return; }
    b.BeginAnimation(SolidColorBrush.ColorProperty, null);
    ((SolidColorBrush)b).Color = to;
  }
  public static string NameOf(ThemeSet t) { return t.Name != "" ? t.Name : L.T("theme." + t.Id); }
  public static void Apply() {
    var t = All.FirstOrDefault(x => x.Id == Settings.Str("theme")) ?? BuiltIn[0];
    Color a;
    if (!TryColor(Settings.Str("accent"), out a)) a = t.Accent;
    BgColor = t.Bg;
    AccentColor = a;
    Bg = B(t.Bg);
    Panel = B(t.Panel);
    Hover = B(t.Hover);
    Ink = B(t.Ink);
    Dim = B(t.Dim);
    usual = a;
    // These two change while the program runs when the colour comes from the game
    Accent = Tint.On ? new SolidColorBrush(a) : B(a);
    OnAccent = Tint.On ? new SolidColorBrush(Over(a)) : B(Over(a));
    Tint.Reset();
    Good = B(C("#4CC38A"));
    Bad = B(C("#F0616D"));
  }
}

static class Ui {
  public static readonly FontFamily Font = new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI"),
      Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
  public static bool Still;      // snapshots and tests: no animation at all
  // Logos are made for dark pictures: on a light theme white letters would disappear
  public static void Halo(Image i) {
    if (!Theme.IsLight) return;
    i.Effect = new System.Windows.Media.Effects.DropShadowEffect {
      Color = Colors.Black, BlurRadius = 18, ShadowDepth = 0, Opacity = .7
    };
  }
  public static bool Moving { get { return !Still && Settings.Bool("animations"); } }
  public static T At<T>(T e, double x, double y) where T : UIElement { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); return e; }
  // Small text for those who sit far from the screen. Headings are big enough already, but never smaller than the text under them
  public static double Size(double s) { double f = Factor; return s <= 20 ? s * f : Math.Max(s, 20 * f); }
  static double windows;      // the size of text chosen in Windows. 0: not asked yet
  public static double Windows {
    get {
      if (windows == 0) {
        int n;
        windows = int.TryParse(Reg.Get(@"Software\Microsoft\Accessibility", "TextScaleFactor"), out n) ? Step(n) : 1;
      }
      return windows;
    }
  }
  // Windows goes up to 225%, the pages have room for 130%
  public static double Step(int percent) { return percent < 108 ? 1 : percent < 123 ? 1.15 : 1.3; }
  public static void AskWindows() { windows = 0; }
  public static double Factor {
    get { string s = Settings.Str("textSize"); return s == "100" ? 1 : s == "115" ? 1.15 : s == "130" ? 1.3 : Windows; }
  }
  public static TextBlock Say(string s, double size, Brush b, bool bold = false) {
    return new TextBlock {
      Text = s, FontSize = Size(size), Foreground = b, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
      TextTrimming = TextTrimming.CharacterEllipsis
    };
  }
  public static TextBlock Wrap(string s, double size, Brush b, double width) {
    size = Size(size);
    return new TextBlock {
      Text = s, FontSize = size, Foreground = b, TextWrapping = TextWrapping.Wrap, Width = width, LineHeight = size * 1.42,
      TextTrimming = TextTrimming.CharacterEllipsis
    };
  }
  // Whole lines only: a height in points would cut the text when it is made larger
  public static void Lines(TextBlock t, int n) { t.MaxHeight = t.LineHeight * n + 1; }
  public static TextBlock Icon(string s, double size, Brush b) {
    return new TextBlock {
      Text = s, FontSize = size, Foreground = b, FontFamily = Icons, VerticalAlignment = VerticalAlignment.Center,
      HorizontalAlignment = HorizontalAlignment.Center
    };
  }
  public static void Move(IAnimatable o, DependencyProperty p, double to, int ms, Action after = null) {
    var d = (DependencyObject)o;
    if (!Moving || ms <= 0) { o.BeginAnimation(p, null); d.SetValue(p, to); if (after != null) after(); return; }
    var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) {
      EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
    };
    if (after != null) a.Completed += (s, e) => after();
    o.BeginAnimation(p, a);
  }
  // Tiles of a section come in one after another, from the side where the section lies
  public static void Wave(IEnumerable<FrameworkElement> l, int way) {
    if (!Moving) return;
    int k = 0;
    foreach (var e in l.Take(30).ToList()) {
      int wait = Math.Min(way < 0 ? 11 : k, 11) * 26;
      if (way < 0) wait = Math.Max(0, 11 - k) * 26;
      k++;
      double x = Canvas.GetLeft(e);
      e.BeginAnimation(UIElement.OpacityProperty, Come(0, 1, wait));
      if (way != 0 && !double.IsNaN(x)) e.BeginAnimation(Canvas.LeftProperty, Come(x + way * 64, x, wait));
    }
  }
  static DoubleAnimationUsingKeyFrames Come(double from, double to, int wait) {
    var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
    Func<int, KeyTime> at = ms => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));
    a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, at(0)));
    if (wait > 0) a.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, at(wait)));
    a.KeyFrames.Add(new EasingDoubleKeyFrame(to, at(wait + 260), new CubicEase { EasingMode = EasingMode.EaseOut }));
    return a;
  }
  // A button gives way under the finger and comes back
  public static void Bump(FrameworkElement e) {
    if (!Moving) return;
    var z = new ScaleTransform(1, 1);
    e.RenderTransformOrigin = new Point(.5, .5);
    e.RenderTransform = z;
    var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
    a.KeyFrames.Add(new EasingDoubleKeyFrame(.925, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90)),
        new QuadraticEase { EasingMode = EasingMode.EaseOut }));
    a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(330)),
        new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .5 }));
    z.BeginAnimation(ScaleTransform.ScaleXProperty, a);
    z.BeginAnimation(ScaleTransform.ScaleYProperty, a);
  }
  public static Border Pill(string icon, string text, double size = 20) {
    var s = new StackPanel {
      Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
      VerticalAlignment = VerticalAlignment.Center
    };
    if (icon != "") s.Children.Add(Icon(icon, size * .9, Theme.Ink));
    if (text != "") {
      var t = Say(text, size, Theme.Ink, true); t.Margin = new Thickness(icon == "" ? 0 : 11, 0, 0, 1); s.Children.Add(t);
    }
    return new Border {
      Child = s, CornerRadius = new CornerRadius(12), Padding = new Thickness(22, 0, 22, 0), Height = size * 2.7,
      Background = Theme.Panel, SnapsToDevicePixels = true
    };
  }
  // A selected button is filled with the accent colour and its text becomes readable on it
  public static void Light(Border b, bool on) {
    b.Background = on ? Theme.Accent : Theme.Panel;
    var s = b.Child as System.Windows.Controls.Panel;
    if (s != null) foreach (var t in s.Children.OfType<TextBlock>()) t.Foreground = on ? Theme.OnAccent : Theme.Ink;
  }
  public static void Click(FrameworkElement e, Action a, Action over = null) {
    e.Cursor = System.Windows.Input.Cursors.Hand;
    if (e is System.Windows.Controls.Panel && ((System.Windows.Controls.Panel)e).Background == null)
      ((System.Windows.Controls.Panel)e).Background = Brushes.Transparent;
    e.MouseLeftButtonUp += (s, x) => { x.Handled = true; a(); };
    if (over != null) e.MouseMove += (s, x) => { if (Win.MouseMoved(x)) over(); };
  }
}
}
