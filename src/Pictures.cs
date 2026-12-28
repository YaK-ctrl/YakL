// Pictures: reading with a small memory cache, and drawn art for demo games and games without a cover.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YakL {

static class Pictures {
  static readonly Dictionary<string, WeakReference> seen = new Dictionary<string, WeakReference>();
  static readonly LinkedList<BitmapSource> covers = new LinkedList<BitmapSource>(), big = new LinkedList<BitmapSource>();
  static void Keep(LinkedList<BitmapSource> l, BitmapSource b, int max) { l.AddLast(b); while (l.Count > max) l.RemoveFirst(); }
  // Runs the reader without reading: only pictures that are still in memory count, anything else gives null
  [ThreadStatic] static bool peek;
  [ThreadStatic] static bool missed;
  public static BitmapSource Peek(Func<BitmapSource> read) {
    peek = true;
    missed = false;
    try { var b = read(); return missed ? null : b; } finally { peek = false; }
  }
  static bool Skip() { if (peek) missed = true; return peek; }
  // Decoded straight to the needed height: a 4K picture for a small tile would only waste memory
  public static BitmapSource Load(string f, int height) {
    if (string.IsNullOrEmpty(f)) return null;
    try {
      var i = new FileInfo(f);
      if (!i.Exists) return null;
      string key = f + "|" + height + "|" + i.LastWriteTimeUtc.Ticks;
      WeakReference w;
      lock (seen) if (seen.TryGetValue(key, out w)) { var had = w.Target as BitmapSource; if (had != null) return had; }
      if (Skip()) return null;
      var b = new BitmapImage();
      b.BeginInit();
      b.CacheOption = BitmapCacheOption.OnLoad;
      b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
      if (height > 0) b.DecodePixelHeight = height;
      b.UriSource = new Uri(f);
      b.EndInit();
      b.Freeze();
      Put(key, b, height);
      return b;
    } catch (Exception e) { Log.Error("picture " + Path.GetFileName(f), e); return null; }
  }
  static void Put(string key, BitmapSource b, int height) {
    lock (seen) {
      if (seen.Count > 600) foreach (string k in seen.Where(x => !x.Value.IsAlive).Select(x => x.Key).ToList()) seen.Remove(k);
      seen[key] = new WeakReference(b);
      if (height > 450) Keep(big, b, 6);
      else Keep(covers, b, 60);
    }
  }
  public static bool Good(byte[] b) {
    try {
      using (var s = new MemoryStream(b)) {
        var d = BitmapDecoder.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        return d.Frames.Count > 0 && d.Frames[0].PixelWidth > 40;
      }
    } catch { return false; }
  }
  public static void Forget() { lock (seen) { seen.Clear(); covers.Clear(); big.Clear(); } }

  // A picture from the internet, kept on disk. Files on this PC are returned as they are
  public static string Web(string url, bool small) {
    if (!url.StartsWith("https://")) return url;
    if (small) url = StoreArt.Small(url.Replace(".1920x1080.", ".600x338."));
    string f = Path.Combine(Paths.Cache, "web", "pic_" + Text.Hash(url).ToString("x8") + Text.Hash(url + "+").ToString("x8")
        + ".jpg");
    if (File.Exists(f)) return f;
    if (Skip() || !Net.Allowed || !Online.Steamy(url) && !StoreArt.Good(url)) return null;
    try {
      byte[] b = Net.Bytes(url);
      return Good(b) && Net.Keep(f, b) ? f : null;
    } catch (Exception e) { Log.Error("web picture", e); return null; }
  }
  static int HeroH { get { return Settings.Bool("sharpArt") ? 900 : 480; } }
  public static BitmapSource Cover(Game g, int height) {
    string f = g.Store == "demo" ? null : Online.Local(g, "cover");
    var b = Load(f, height);
    // A wide or square box is shown whole, over a soft copy of itself
    if (b != null && b.PixelWidth > b.PixelHeight * .82)
      return Drawn("whole|" + f + "|" + File.GetLastWriteTimeUtc(f).Ticks, height,
          () => Painter.Whole(b, height * 2 / 3, height));
    if (b != null) return b;
    return Drawn("cover|" + g.Id + "|" + g.Title + "|" + g.Program, height, () => Painter.Cover(g, height * 2 / 3, height));
  }
  public static bool HasCover(Game g) { return g.Store == "demo" || Online.Local(g, "cover") != null; }
  public static BitmapSource Hero(Game g) {
    int h = HeroH;
    if (g.Store == "demo") return Drawn("hero|" + g.Id, h, () => Painter.Scene(g, (int)(h * 3.1), h));
    var b = Load(Online.Local(g, "hero"), h);
    if (b != null) return b;
    // No wide picture: a soft glow in the colours of the cover
    string f = Online.Local(g, "cover");
    var c = Load(f, 200);
    if (c == null) return Drawn("glow|" + g.Id + "|" + g.Title, 300, () => Painter.Glow(Painter.Cover(g, 133, 200), 930, 300));
    return Drawn("glow|" + f + "|" + File.GetLastWriteTimeUtc(f).Ticks, 300, () => Painter.Glow(c, 930, 300));
  }
  public static BitmapSource Logo(Game g) { return g.Store == "demo" ? null : Load(Online.Local(g, "logo"), 300); }
  static BitmapSource Drawn(string name, int height, Func<BitmapSource> make) {
    string key = name + "|" + height;
    WeakReference w;
    lock (seen) if (seen.TryGetValue(key, out w)) { var had = w.Target as BitmapSource; if (had != null) return had; }
    if (Skip()) return null;
    var b = make();
    if (b == null) return null;
    Put(key, b, height);
    return b;
  }
  // The icon of a program, for the Apps section
  public static BitmapSource Icon(Game g) {
    return File.Exists(g.Program) ? FileIcon(g.Program) : HasCover(g) ? Cover(g, 200) : null;
  }
  public static BitmapSource FileIcon(string f) { return Drawn("icon|" + f, 32, () => BigIcon(f) ?? ReadIcon(f)); }
  [DllImport("user32.dll", CharSet = CharSet.Unicode)]
  static extern uint PrivateExtractIconsW(string file, int index, int w, int h, IntPtr[] icons, uint[] ids, uint count, uint flags);
  [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
  // The large picture inside a program. Null when the program has no icon of its own
  public static BitmapSource BigIcon(string f) {
    var h = new IntPtr[1];
    try {
      if (PrivateExtractIconsW(f, 0, 256, 256, h, new uint[1], 1, 0) != 1 || h[0] == IntPtr.Zero) return null;
      var b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
      b.Freeze();
      return b;
    } catch { return null; }
    finally { if (h[0] != IntPtr.Zero) DestroyIcon(h[0]); }
  }
  static BitmapSource ReadIcon(string f) {
    try {
      using (var i = System.Drawing.Icon.ExtractAssociatedIcon(f)) {
        var b = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions());
        b.Freeze();
        return b;
      }
    } catch { return null; }
  }
}

// Invented games for the first look and for screenshots. No real names, no borrowed art
static class Demo {
  static Game G(int n, string name, string scene, double hours, int days, string about) {
    return new Game {
      Id = "demo:" + n, Store = "demo", Name = name, Args = scene, WorkDir = about, StoreSeconds = (long)(hours * 3600),
      StoreLast = days < 0 ? 0 : Library.Unix(DateTime.UtcNow.AddDays(-days))
    };
  }
  static List<Game> list;
  public static List<Game> Games {
    get {
      if (list == null) list = new List<Game> {
        G(1, "Last Lantern Valley", "forest", 42.5, 0, "demo.1"), G(2, "Neon Tideway", "city", 18, 1, "demo.2"),
            G(3, "The Ninth Lighthouse", "sea", 7.2, 3, "demo.3"),
        G(4, "Mosskeep Chronicles", "hills", 96, 5, "demo.4"), G(5, "Starhauler Nine", "space", 31, 9, "demo.5"),
            G(6, "Whitepeak Rescue", "snow", 12, 14, "demo.6"),
        G(7, "Paper Fox Ronin", "paper", 5.5, 20, "demo.7"), G(8, "Echoes Below Zero-Six", "deep", 23, 33, "demo.8"),
            G(9, "Clockwork Orchard", "forest", 64, 48, "demo.9"),
        G(10, "Dustline Couriers", "desert", 15, 70, "demo.10"), G(11, "Moonlit Vault Job", "city", 9, 100, "demo.11"),
            G(12, "Tiny Rail Republic", "hills", 0, -1, "demo.12")
      };
      return list;
    }
  }
}

static class Painter {
  static Color Hsv(double h, double s, double v) {
    h = (h % 360 + 360) % 360 / 60;
    int i = (int)h;
    double f = h - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
    double[] c = i == 0 ? new[] { v, t, p } : i == 1 ? new[] { q, v, p } : i == 2 ? new[] { p, v, t } : i == 3
        ? new[] { p, q, v } : i == 4 ? new[] { t, p, v } : new[] { v, p, q };
    return Color.FromRgb((byte)(c[0] * 255), (byte)(c[1] * 255), (byte)(c[2] * 255));
  }
  static Brush Fill(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
  static Brush Fade(Color a, Color b, double angle = 90) { var g = new LinearGradientBrush(a, b, angle); g.Freeze(); return g; }
  static BitmapSource Render(int w, int h, Action<DrawingContext> draw) {
    var v = new DrawingVisual();
    using (var d = v.RenderOpen()) draw(d);
    var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
    r.Render(v);
    r.Freeze();
    return r;
  }
  static BitmapSource Soft(BitmapSource b, int w, int h, double blur, double light) {
    var v = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = blur } };
    double k = Math.Max((double)w / b.PixelWidth, (double)h / b.PixelHeight) * 1.25, pw = b.PixelWidth * k,
        ph = b.PixelHeight * k;
    using (var d = v.RenderOpen()) d.DrawImage(b, new Rect((w - pw) / 2, (h - ph) / 2, pw, ph));
    var shade = new DrawingVisual();
    using (var d = shade.RenderOpen())
      d.DrawRectangle(Fill(Color.FromArgb((byte)(255 * (1 - light)), 0, 0, 0)), null, new Rect(0, 0, w, h));
    var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
    r.Render(v);
    r.Render(shade);
    r.Freeze();
    return r;
  }
  public static BitmapSource Glow(BitmapSource b, int w, int h) { return Soft(b, w, h, 90, .6); }
  public static BitmapSource Whole(BitmapSource b, int w, int h) {
    var back = Soft(b, w, h, 40, .55);
    double k = Math.Min((double)w / b.PixelWidth, (double)h / b.PixelHeight), pw = b.PixelWidth * k, ph = b.PixelHeight * k;
    return Render(w, h, d => {
      d.DrawImage(back, new Rect(0, 0, w, h));
      d.DrawImage(b, new Rect((w - pw) / 2, (h - ph) / 2, pw, ph));
    });
  }
  static double Hue(Game g) {
    string s = g.Args;
    double n = Text.Hash(g.Name) % 40;
    return s == "forest" ? 95 + n * 2 : s == "city" ? 270 + n * 1.5 : s == "sea" ? 195 + n * .5 : s == "hills" ? 30 + n * 2
        : s == "space" ? 235 + n : s == "snow" ? 205 + n * .4 : s == "paper" ? 5 + n * .5 : s == "deep" ? 170 + n * .5
        : s == "desert" ? 22 + n * .3 : Text.Hash(g.Name) % 360;
  }

  public static BitmapSource Scene(Game g, int w, int h) { return Render(w, h, d => Paint(d, g, w, h)); }
  static void Paint(DrawingContext d, Game g, double w, double h) {
    var rnd = new Random((int)(Text.Hash(g.Name) & 0x7fffffff));
    double hue = Hue(g);
    string s = g.Args;
    bool night = s == "space" || s == "city" || s == "deep";
    d.DrawRectangle(Fade(Hsv(hue + 25, .75, night ? .13 : .3), Hsv(hue - 15, night ? .7 : .55, night ? .42 : .88)), null,
        new Rect(0, 0, w, h));
    if (night || s == "snow")
      for (int k = 0; k < 170; k++)
        d.DrawEllipse(Fill(Color.FromArgb((byte)rnd.Next(50, 220), 255, 255, 255)), null,
            new Point(rnd.NextDouble() * w, rnd.NextDouble() * h * .75), h * .0016 * (1 + rnd.NextDouble()),
            h * .0016 * (1 + rnd.NextDouble()));
    // sun, moon or planet with a soft halo
    double x = w * (.62 + rnd.NextDouble() * .2), y = h * (.24 + rnd.NextDouble() * .14), r = h * (s == "space" ? .23 : .1);
    Color sun = Hsv(hue - 25, .25, 1);
    var halo = new RadialGradientBrush(Color.FromArgb(150, sun.R, sun.G, sun.B), Color.FromArgb(0, sun.R, sun.G, sun.B));
    halo.Freeze();
    d.DrawEllipse(halo, null, new Point(x, y), r * 4, r * 4);
    d.DrawEllipse(s == "space" ? Fade(Hsv(hue - 60, .5, .95), Hsv(hue, .8, .3), 35) : Fill(sun), null, new Point(x, y), r, r);
    if (s == "space") {
      d.PushTransform(new RotateTransform(-18, x, y));
      d.DrawEllipse(null, new Pen(Fill(Color.FromArgb(170, 255, 240, 220)), h * .012), new Point(x, y), r * 1.75, r * .32);
      d.Pop();
      d.DrawEllipse(Fade(Hsv(hue + 60, .4, .8), Hsv(hue + 60, .7, .2), 40), null, new Point(w * .4, h * .2), r * .2, r * .2);
    }
    int layers = s == "sea" || s == "paper" ? 3 : 4;
    for (int k = 0; k < layers; k++) {
      double depth = (k + 1.0) / layers, baseY = h * (.52 + .13 * k);
      Color c = Hsv(hue + 12 * k, .55 + .1 * k, (night ? .3 : .6) * (1 - depth * .82));
      if (s == "city" && k > 0) {
        for (double bx = -20; bx < w; ) {
          double bw = h * (.05 + rnd.NextDouble() * .09), bh = h * (.12 + rnd.NextDouble() * .36) * (1.1 - depth * .3),
              top = baseY - bh + h * .15;
          d.DrawRectangle(Fill(c), null, new Rect(bx, top, bw, h - top + 2));
          if (k < 3)
            for (double wy = top + h * .015; wy < h * .92; wy += h * .025)
              for (double wx = bx + h * .01; wx < bx + bw - h * .012; wx += h * .018)
                if (rnd.Next(4) == 0)
                  d.DrawRectangle(Fill(Hsv(rnd.Next(2) == 0 ? hue + 60 : 45, .5, 1)), null, new Rect(wx, wy, h * .007, h * .009));
          bx += bw + h * .004;
        }
        continue;
      }
      if (s == "sea" && k > 0) {
        d.DrawRectangle(Fade(Hsv(hue, .6, .5 / k), Hsv(hue + 15, .8, .12)), null, new Rect(0, baseY, w, h));
        for (int q = 0; q < 60; q++) {
          double ly = baseY + rnd.NextDouble() * (h - baseY), lw = h * .1 * rnd.NextDouble();
          d.DrawRectangle(Fill(Color.FromArgb(46, 255, 255, 255)), null,
              new Rect(x - h * .35 + rnd.NextDouble() * h * .7 - lw / 2, ly, lw, h * .003));
        }
        continue;
      }
      double rough = s == "snow" || s == "paper" ? 1.7 : s == "desert" ? .45 : s == "deep" ? 1.4 : 1, a1 = rnd.NextDouble() * 9,
          a2 = rnd.NextDouble() * 9, a3 = rnd.NextDouble() * 9;
      Func<double, double> line = q => baseY - h * .1 * rough * (Math.Sin(q / h * 1.7 + a1) * .8
          + Math.Sin(q / h * 4.1 + a2) * .4 + (s == "snow" || s == "deep" ? Math.Abs(Math.Sin(q / h * 6 + a3)) * .7
          : Math.Sin(q / h * 9 + a3) * .13));
      var geo = new StreamGeometry();
      using (var o = geo.Open()) {
        o.BeginFigure(new Point(0, h + 2), true, true);
        for (double q = 0; q <= w + 12; q += h * .012) o.LineTo(new Point(q, line(q)), false, false);
        o.LineTo(new Point(w + 12, h + 2), false, false);
      }
      geo.Freeze();
      d.DrawGeometry(s == "snow" && k < 2 ? Fade(Hsv(hue, .12, .95), Hsv(hue, .5, .45)) : Fill(c), null, geo);
      if (s == "forest" && k > 0)
        for (double q = 0; q < w; q += h * (.02 + .02 * k) * (.6 + rnd.NextDouble())) {
          double ty = line(q) + h * .015, th = h * (.05 + .05 * k) * (.7 + rnd.NextDouble() * .7);
          var tree = new StreamGeometry();
          using (var o = tree.Open()) {
            o.BeginFigure(new Point(q, ty - th), true, true);
            o.LineTo(new Point(q + th * .24, ty), false, false);
            o.LineTo(new Point(q - th * .24, ty), false, false);
          }
          tree.Freeze();
          d.DrawGeometry(Fill(c), null, tree);
        }
    }
    if (s == "sea") {
      double lx = w * .47, by = h * .66;
      d.DrawRectangle(Fill(Hsv(hue, .6, .1)), null, new Rect(lx - h * .11, by, h * .22, h * .05));
      d.DrawRectangle(Fill(Hsv(hue, .3, .14)), null, new Rect(lx - h * .018, by - h * .3, h * .036, h * .31));
      d.DrawEllipse(Fill(Hsv(48, .5, 1)), null, new Point(lx, by - h * .31), h * .022, h * .022);
      var beam = new StreamGeometry();
      using (var o = beam.Open()) {
        o.BeginFigure(new Point(lx, by - h * .31), true, true);
        o.LineTo(new Point(w * .05, by - h * .5), false, false);
        o.LineTo(new Point(w * .05, by - h * .2), false, false);
      }
      beam.Freeze();
      d.DrawGeometry(Fade(Color.FromArgb(0, 255, 240, 190), Color.FromArgb(110, 255, 240, 190), 0), null, beam);
    }
    if (s == "forest" || s == "deep")
      for (int k = 0; k < 45; k++) {
        var p = new Point(rnd.NextDouble() * w, h * (.45 + rnd.NextDouble() * .5));
        double z = h * .004 * (1 + rnd.NextDouble());
        d.DrawEllipse(Fill(Color.FromArgb(50, 255, 226, 140)), null, p, z * 3, z * 3);
        d.DrawEllipse(Fill(Color.FromArgb(230, 255, 236, 170)), null, p, z, z);
      }
  }
  // Demo cover: the scene with a title. Real game without art: a quiet gradient with its icon and name
  public static BitmapSource Cover(Game g, int w, int h) {
    // the icon of an emulator or of a store would be the same on all their games
    var icon = g.Store == "demo" || g.Rom != "" || g.Client || !File.Exists(g.Program) ? null : Pictures.BigIcon(g.Program);
    double side = w * .4, gap = w * .1;
    return Render(w, h, d => {
      if (g.Store == "demo") {
        d.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        d.PushTransform(new TranslateTransform(-h * .55, 0));
        Paint(d, g, h * 1.6, h);
        d.Pop();
        d.Pop();
        d.DrawRectangle(Fade(Color.FromArgb(150, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)), null, new Rect(0, 0, w, h * .5));
      }
      else {
        double hue = Text.Hash(Text.Norm(g.Title)) % 360;
        d.DrawRectangle(Fade(Hsv(hue, .45, .38), Hsv(hue + 35, .55, .14), 60), null, new Rect(0, 0, w, h));
        d.DrawEllipse(Fill(Color.FromArgb(18, 255, 255, 255)), null, new Point(w * .85, h * .16), w * .5, w * .5);
        d.DrawEllipse(Fill(Color.FromArgb(14, 255, 255, 255)), null, new Point(w * .1, h * .95), w * .6, w * .6);
      }
      FormattedText t = null;
      for (double size = w * .135; size > w * .06; size *= .9) {      // the longest word must fit
#pragma warning disable 618
        t = new FormattedText(g.Title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold,
            FontStretches.Normal), size, Brushes.White) { TextAlignment = TextAlignment.Center };
#pragma warning restore 618
        if (t.MinWidth <= w * .86) { t.MaxTextWidth = w * .88; if (t.Height < h * (icon == null ? .6 : .4)) break; }
      }
      t.MaxTextWidth = w * .88;
      t.MaxTextHeight = h * (icon == null ? .7 : .45);
      t.Trimming = TextTrimming.CharacterEllipsis;
      double top = icon == null ? (h - t.Height) / 2 : (h - t.Height - side - gap) / 2;
      if (icon != null) { d.DrawImage(icon, new Rect((w - side) / 2, top, side, side)); top += side + gap; }
      d.DrawText(t, new Point(w * .06, g.Store == "demo" ? h * .07 : top));
    });
  }
}
}
