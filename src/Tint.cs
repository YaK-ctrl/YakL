// Small decorations: the highlight takes its colour from the cover of the selected game, and snow in the background.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace YakL {

static class Tint {
  static readonly Dictionary<string, Color?> known = new Dictionary<string, Color?>();
  static string now = "";
  public static bool On { get { return Settings.Str("accent") == "game"; } }
  // The theme was applied again, or the game has a new cover
  public static void Reset(string id = null) {
    now = "";
    if (id != null) lock (known) known.Remove(id);
  }
  public static void Follow(Dispatcher ui, Game g) {
    if (!On) return;
    string id = g == null || g.IsApp ? "" : g.Id;
    if (id == now) return;
    now = id;
    Color? c = null;
    bool had;
    lock (known) had = known.TryGetValue(id, out c);
    if (id == "" || had) { Theme.Follow(c); return; }
    Loader.Ask(ui, () => now == id, () => {
      c = Of(Pictures.Cover(g, 200), Theme.IsLight);
      lock (known) { if (known.Count > 2000) known.Clear(); known[id] = c; }
      return null;
    }, b => Theme.Follow(c));
  }
  // The strongest colour of a picture, made calm and readable. Grey pictures have none
  public static Color? Of(BitmapSource b, bool light) {
    if (b == null) return null;
    b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0);
    int w = b.PixelWidth, h = b.PixelHeight, all = 0;
    var p = new byte[w * h * 4];
    b.CopyPixels(p, w * 4, 0);
    var sum = new double[24];
    for (int y = 0; y < h; y += 3)
      for (int x = 0; x < w; x += 3) {
        int i = (y * w + x) * 4;
        double hue, s, v;
        Hsv(p[i + 2], p[i + 1], p[i], out hue, out s, out v);
        all++;
        if (s > .3 && v > .25) sum[(int)(hue / 15) % 24] += s * v;
      }
    int best = 0;
    double most = 0;
    for (int k = 0; k < 24; k++) {
      double t = sum[k] + (sum[(k + 1) % 24] + sum[(k + 23) % 24]) * .6;
      if (t > most) { most = t; best = k; }
    }
    if (all == 0 || most / all < .02) return null;
    double left = sum[(best + 23) % 24], right = sum[(best + 1) % 24];
    double middle = (best + .5 + (right - left) / (right + left + sum[best]) + 24) % 24 * 15;
    double sat = light ? .8 : .7, val = light ? .75 : .97;
    var c = Rgb(middle, sat, val);
    // Blue and red look darker than yellow: go on until the text on it can be read well
    for (int k = 0; k < 14 && (light ? Theme.Light(c) > .42 : Theme.Light(c) < .57); k++) {
      if (light) val -= .04; else sat -= .04;
      c = Rgb(middle, sat, val);
    }
    return c;
  }
  static void Hsv(double r, double g, double b, out double h, out double s, out double v) {
    double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
    v = max / 255;
    s = max == 0 ? 0 : d / max;
    h = d == 0 ? 0 : max == r ? (g - b) / d : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
    h = (h * 60 + 360) % 360;
  }
  public static Color Rgb(double h, double s, double v) {
    Func<double, byte> f = n => {
      double k = (n + h / 60) % 6;
      return (byte)Math.Round(255 * (v - v * s * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k)))));
    };
    return Color.FromRgb(f(5), f(3), f(1));
  }
}

class Snow : Canvas {
  bool on;
  public Snow() { IsHitTestVisible = false; SizeChanged += (s, e) => { if (on) { Run(false); Run(true); } }; }
  public void Run(bool go) {
    go &= Ui.Moving;
    if (go == on && (!go || Children.Count > 0)) return;
    on = go;
    Children.Clear();
    if (!go || ActualHeight < 10) return;
    var dice = new Random(7);
    for (int k = 0; k < 42; k++) {
      double size = 2 + dice.NextDouble() * 5 * ActualHeight / 900, near = size / 7, seconds = 26 - near * 12;
      var t = new TranslateTransform();
      var f = new Ellipse { Width = size, Height = size, Fill = Brushes.White, Opacity = .12 + near * .38, RenderTransform = t };
      if (Theme.IsLight) f.Fill = Brushes.SlateGray;
      SetLeft(f, dice.NextDouble() * ActualWidth);
      SetTop(f, -20);
      Children.Add(f);
      var down = new DoubleAnimation(0, ActualHeight + 40, TimeSpan.FromSeconds(seconds)) {
        RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-seconds * dice.NextDouble())
      };
      var side = new DoubleAnimation(-18, 18, TimeSpan.FromSeconds(3 + dice.NextDouble() * 3)) {
        AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
      };
      Timeline.SetDesiredFrameRate(down, 30);
      Timeline.SetDesiredFrameRate(side, 30);
      t.BeginAnimation(TranslateTransform.YProperty, down);
      t.BeginAnimation(TranslateTransform.XProperty, side);
    }
  }
}
}
