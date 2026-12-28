// A finger on a touch screen, or the mouse with its left button held down. Windows reports both in the same way.
using System;
using System.Windows;

namespace YakL {

// Tells a tap from a pull and counts the steps that the page has to follow
class Swipe {
  public const double Far = 40;      // canvas pixels: less than that is a tap of a shaky hand
  Point from; bool down, side; int done;
  public bool Pulled { get; private set; }
  public void Down(Point p) { from = p; down = true; Pulled = false; done = 0; }
  // True after a pull: what lies under the finger was not pressed
  public bool Up() { bool r = Pulled; down = Pulled = false; return r; }
  // New steps since the last call, plus is to the right or down. A step of 0: the page cannot be pulled this way
  public int Move(Point p, double stepX, double stepY, out bool sideways) {
    sideways = false;
    if (!down) return 0;
    double x = p.X - from.X, y = p.Y - from.Y;
    if (!Pulled) {
      if (Math.Max(Math.Abs(x), Math.Abs(y)) < Far) return 0;
      Pulled = true;
      side = Math.Abs(x) > Math.Abs(y);
    }
    sideways = side;
    double step = side ? stepX : stepY, way = side ? x : y;
    if (step <= 0) return 0;
    int want = Math.Abs(way) < Far ? 0 : Math.Sign(way) * (1 + (int)((Math.Abs(way) - Far) / step)), d = want - done;
    done = want;
    return d;
  }
}
}
