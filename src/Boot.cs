// While a game is starting: its picture stays on the screen until the window of the game appears. No bare desktop in between.
using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace YakL {

class Boot : Grid {
  const double Most = 45;      // the game may not have started at all
  readonly Game g;
  readonly Action<bool> end;   // true: the game has a window
  readonly DateTime from = DateTime.Now;
  readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
  readonly TextBlock says, hide;
  volatile int seen;           // 1: the window of the game, 2: another window is in front (a launcher of the game, a question)
  int busy;
  bool over;
  public Boot(Win w, Game game, Action<bool> end) {
    g = game;
    this.end = end;
    Background = Brushes.Black;
    ClipToBounds = true;
    SetZIndex(this, 50);
    MouseLeftButtonDown += (s, e) => e.Handled = true;
    MouseLeftButtonUp += (s, e) => { e.Handled = true; Hide(); };
    var h = Pictures.Hero(g);
    if (h != null) {
      var come = new ScaleTransform(1, 1);
      var zoom = new ScaleTransform(1.05, 1.05);
      var both = new TransformGroup();
      both.Children.Add(come);
      both.Children.Add(zoom);
      Children.Add(new Image {
        Source = h, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(.5, .5), RenderTransform = both
      });
      if (Ui.Moving) {
        var near = new DoubleAnimation(1.14, 1, TimeSpan.FromSeconds(2.4)) { EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } };
        var swim = new DoubleAnimation(1.05, 1.16, TimeSpan.FromSeconds(9)) {
          AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) {
          come.BeginAnimation(p, near);
          zoom.BeginAnimation(p, swim);
        }
      }
    }
    Func<byte, Color> black = a => Color.FromArgb(a, 0, 0, 0);
    Children.Add(new Border { Background = new LinearGradientBrush(new GradientStopCollection {
      new GradientStop(black(70), 0), new GradientStop(black(60), .45), new GradientStop(black(235), 1)
    }, new Point(0, 0), new Point(0, 1)) });

    var c = new Canvas { Width = w.W, Height = Win.H };
    var logo = Pictures.Logo(g);
    FrameworkElement name;
    if (logo != null) {
      name = new Image { Source = logo, MaxWidth = 480, MaxHeight = 150, Stretch = Stretch.Uniform };
      Ui.Halo((Image)name);
    } else name = Ui.Wrap(g.Title, 56, Brushes.White, 1100);
    name.Measure(new Size(1100, 220));
    c.Children.Add(Ui.At(name, Win.Side, 712 - name.DesiredSize.Height));
    says = Ui.Say(L.T("boot.go"), 22, Brushes.White);
    c.Children.Add(Ui.At(says, Win.Side, 738));
    var line = new Canvas { Width = 320, Height = 3, ClipToBounds = true, Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)) };
    var run = new TranslateTransform(-110, 0);
    line.Children.Add(new Border { Width = 110, Height = 3, CornerRadius = new CornerRadius(1.5), Background = Brushes.White, RenderTransform = run });
    c.Children.Add(Ui.At(line, Win.Side, 784));
    if (Ui.Moving)
      run.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-110, 320, TimeSpan.FromMilliseconds(1500)) {
        RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
      });
    hide = Ui.Say(L.T("boot.hide", w.PadMode ? HintBar.Sign(Act.Back, Pads.Glyphs, Settings.Bool("padSwapOk")) : "Esc"), 18, Brushes.White);
    hide.Opacity = 0;
    c.Children.Add(Ui.At(hide, Win.Side, 830));
    Children.Add(new Viewbox { Child = c, Stretch = Stretch.Uniform });
    if (Ui.Still) return;
    Opacity = 0;
    Ui.Move(this, OpacityProperty, 1, 500);
    timer.Tick += (s, e) => Tick();
    timer.Start();
  }
  void Tick() {
    double sec = (DateTime.Now - from).TotalSeconds;
    if (sec > 5 && hide.Opacity == 0) Ui.Move(hide, OpacityProperty, .7, 400);
    if (sec > 15) says.Text = L.T("boot.long");
    if (sec > Most || seen > 0 && sec > 1.4) { Finish(seen == 1); return; }
    if (Interlocked.Exchange(ref busy, 1) == 1) return;
    Work.Run("boot", () => { try { int n = Runner.Look(g); if (n > 0) seen = n; } finally { busy = 0; } });
  }
  void Finish(bool game) {
    if (over) return;
    Log.Write("start screen: " + (game ? "the game is here" : seen == 2 ? "another window" : "nothing came") + ", "
        + (int)(DateTime.Now - from).TotalSeconds + " s");
    Drop();
    end(game);
  }
  // The player does not want to wait: the launcher is back, the game goes on starting
  public void Hide() { if (over) return; Drop(); }
  public new void Drop() {
    over = true;
    timer.Stop();
    var p = Parent as Panel;
    if (p != null) p.Children.Remove(this);
  }
  public bool Over { get { return over; } }
}
}
