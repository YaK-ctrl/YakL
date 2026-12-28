// The full-screen launcher is taken by its top edge and dragged to another monitor. There it fills the screen again.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace YakL {

class Carry {
  [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
  [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
  [DllImport("user32.dll")] static extern bool GetCursorPos(out Pt p);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box r);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int flags);
  const double Edge = 190;
  readonly Win w;
  bool down;
  Pt from;
  Box box;
  public bool On { get; private set; }
  public Carry(Win win) { w = win; }
  public static bool Can {
    get { return Settings.Bool("carry") && Settings.Bool("fullscreen") && System.Windows.Forms.Screen.AllScreens.Length > 1; }
  }
  // y: in units of the page, where the button of the mouse was pressed
  public void Down(double y) {
    down = On = false;
    if (y > Edge || w.Pop != null || !Can || Ui.Still) return;
    GetCursorPos(out from);
    GetWindowRect(new WindowInteropHelper(w).Handle, out box);
    down = true;
  }
  // True: the window follows the cursor, nobody else gets this movement
  public bool Move(bool pressed) {
    if (!down) return false;
    if (!pressed) { Up(); return false; }
    Pt p;
    GetCursorPos(out p);
    int x = p.X - from.X, y = p.Y - from.Y;
    if (!On) {
      if (Math.Abs(x) < 16 && Math.Abs(y) < 16) return false;
      On = true;
      w.CaptureMouse();
      w.Cursor = Cursors.SizeAll;
    }
    SetWindowPos(new WindowInteropHelper(w).Handle, IntPtr.Zero, box.L + x, box.T + y, 0, 0, 0x15);
    return true;
  }
  // True: it was a move, not a click
  public bool Up() {
    bool was = On;
    down = On = false;
    if (!was) return false;
    w.ReleaseMouseCapture();
    w.Cursor = null;
    Pt p;
    GetCursorPos(out p);
    To(System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)));
    return true;
  }
  static void To(System.Windows.Forms.Screen s) { Settings.Set("monitor", s.Primary ? "" : s.DeviceName); }
  // The same for a controller: the next monitor, round and round
  public static int After(int now, int count) { return count == 0 ? 0 : (now + 1) % count; }
  public static void Next(Win w) {
    var all = System.Windows.Forms.Screen.AllScreens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToList();
    var now = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(w).Handle);
    To(all[After(all.FindIndex(s => s.DeviceName == now.DeviceName), all.Count)]);
  }
}
}
