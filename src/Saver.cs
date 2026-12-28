// A black screen with a clock that keeps moving: nothing is burned into an OLED monitor or a TV.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace YakL {

class Saver : Canvas {
  readonly StackPanel clock = new StackPanel();
  readonly TextBlock time, date;
  readonly DispatcherTimer timer;
  readonly Random dice = new Random();
  int ticks;
  public Saver() {
    Background = Brushes.Black;
    var ink = new SolidColorBrush(Color.FromRgb(150, 150, 150));
    ink.Freeze();
    time = Ui.Say("", 96, ink);
    date = Ui.Say("", 24, ink);
    date.HorizontalAlignment = HorizontalAlignment.Center;
    clock.Children.Add(time);
    clock.Children.Add(date);
    Children.Add(clock);
    timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    timer.Tick += (s, e) => { Write(); if (++ticks % 20 == 0) Ui.Move(clock, OpacityProperty, 0, 900, Jump); };
    Loaded += (s, e) => { Write(); Jump(); timer.Start(); };
    Unloaded += (s, e) => timer.Stop();
  }
  void Write() {
    var now = DateTime.Now;
    string t = now.ToString(Settings.Bool("clock24") ? "HH:mm" : "h:mm tt", System.Globalization.CultureInfo.InvariantCulture);
    if (time.Text == t) return;
    time.Text = t;
    date.Text = now.ToString("dddd", L.Culture) + ", " + L.Date(now, false);
  }
  void Jump() {
    clock.Measure(new Size(2000, 1000));
    double x = Math.Max(0, ActualWidth - clock.DesiredSize.Width), y = Math.Max(0, ActualHeight - clock.DesiredSize.Height);
    SetLeft(clock, x * (.05 + .9 * dice.NextDouble()));
    SetTop(clock, y * (.05 + .9 * dice.NextDouble()));
    clock.Opacity = 0;
    Ui.Move(clock, OpacityProperty, 1, 900);
  }
}
}
