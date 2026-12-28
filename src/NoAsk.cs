// Some games ask for administrator rights without a need, and Windows darkens the screen with a question before every start.
// Here such a game is started with usual rights. Nothing in Windows is changed: it is a wish for this one start.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace YakL {

static class NoAsk {
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string f, IntPtr h, uint k);
  [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr m);
  [DllImport("kernel32.dll")] static extern IntPtr FindResource(IntPtr m, IntPtr n, IntPtr t);
  [DllImport("kernel32.dll")] static extern IntPtr LoadResource(IntPtr m, IntPtr r);
  [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr r);
  [DllImport("kernel32.dll")] static extern int SizeofResource(IntPtr m, IntPtr r);
  // The game itself says in its file that it wants to be an administrator. The file is only read, not started
  public static bool Wants(string exe) {
    if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)) return false;
    IntPtr m = LoadLibraryEx(exe, IntPtr.Zero, 0x22);
    if (m == IntPtr.Zero) return false;
    try {
      IntPtr r = FindResource(m, (IntPtr)1, (IntPtr)24);
      if (r == IntPtr.Zero) return false;
      int n = SizeofResource(m, r);
      IntPtr p = LockResource(LoadResource(m, r));
      if (n <= 0 || p == IntPtr.Zero) return false;
      var b = new byte[n];
      Marshal.Copy(p, b, 0, n);
      return Asks(Encoding.UTF8.GetString(b));
    } finally { FreeLibrary(m); }
  }
  public static bool Asks(string manifest) { return manifest.Contains("requireAdministrator") || manifest.Contains("highestAvailable"); }
  public static bool For(Game g) {
    return g.NoAsk && Settings.Bool("noAsk") && g.Program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
  }
  public static void Start(string exe, string args, string dir) {
    var i = new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = dir };
    i.EnvironmentVariables["__COMPAT_LAYER"] = "RunAsInvoker";
    using (Process.Start(i)) { }
  }
  public static Entry Row(Win w, Game g) {
    if (!Settings.Bool("noAsk") || !g.Own || !g.NoAsk && !Wants(g.Program)) return null;
    return new Entry { Text = L.T("noask.title"), Value = () => L.T(g.NoAsk ? "asx.on" : "asx.off"), Do = () => {
      g.NoAsk = !g.NoAsk;
      Library.Keep(g);
      w.Toast(L.T(g.NoAsk ? "noask.on" : "done"));
    } };
  }
}
}
