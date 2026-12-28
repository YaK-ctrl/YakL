// Sleep, restart and turning off the PC, without getting up from the sofa.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace YakL {

static class Power {
  // The command for Windows. Without /f: programs may ask about unsaved work
  public static string Command(string what) { return what == "restart" ? "/r /t 0" : what == "off" ? "/s /t 0" : ""; }
  public static void Do(string what) {
    Log.Write("power: " + what);
    if (Test.NoDialogs) return;
    Work.Run("power", () => {
      if (what == "sleep") {
        System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false); return;
      }
      string f = Path.Combine(Environment.SystemDirectory, "shutdown.exe");
      if (Command(what) != "")
        using (Process.Start(new ProcessStartInfo(f, Command(what)) { UseShellExecute = false, CreateNoWindow = true })) { }
    });
  }
}

// The battery of a laptop or of a handheld PC
static class Mains {
  [StructLayout(LayoutKind.Sequential)] struct Status { public byte Line, Flag, Percent, Saver; public int Left, Full; }
  [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out Status s);
  public static byte[] Fake;      // tests: line, flag, percent
  static bool Read(out Status s) {
    s = new Status();
    if (Fake != null) { s.Line = Fake[0]; s.Flag = Fake[1]; s.Percent = Fake[2]; }
    else if (Ui.Still || !GetSystemPowerStatus(out s)) return false;
    // 128: there is no battery, 255: Windows does not know
    return s.Flag != 255 && (s.Flag & 128) == 0 && s.Percent <= 100;
  }
  // -1: this PC has no battery
  public static int Level(out bool charging) {
    Status s;
    bool has = Read(out s);
    charging = has && s.Line == 1;
    return has ? s.Percent : -1;
  }
  public static bool Any { get { Status s; return Read(out s); } }
  // The heaviest effects rest while the PC lives on its battery
  public static bool Save { get { Status s; return Settings.Bool("batterySave") && Read(out s) && s.Line == 0; } }
  public static string Icon(int level) { return level >= 95 ? "\uE83F" : ((char)(0xE850 + Math.Max(0, Math.Min(9, level / 10)))).ToString(); }
}

// Turns the PC off, or puts it to sleep, when Steam has downloaded everything. Chosen for one evening: nothing is remembered
static class AfterLoads {
  const int Every = 30, Calm = 6;      // seconds between looks; so many quiet looks in a row mean that all is done
  public static string What = "";      // "", "sleep" or "off"
  static DispatcherTimer timer;
  static bool saw, looking;
  static int calm;
  public static void Set(Win w, string what) {
    What = what;
    saw = false;
    calm = 0;
    if (timer != null) timer.Stop();
    timer = null;
    if (what == "" || Ui.Still) return;
    timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Every) };
    timer.Tick += (s, e) => Look(w);
    timer.Start();
    Look(w);
  }
  static void Look(Win w) {
    if (looking) return;
    looking = true;
    Work.Run("after downloads", () => {
      int n = 1;
      try { n = Loads.Busy(); } finally {
        w.Later(() => {
          looking = false; if (What != "" && Step(n, Runner.Now != null)) { string x = What; Set(w, ""); Ask(w, x); }
        });
      }
    });
  }
  // n: how many games are being downloaded or unpacked. True when it is time
  public static bool Step(int n, bool playing) {
    if (n > 0) { saw = true; calm = 0; return false; }
    if (playing) { calm = 0; return false; }
    return saw && ++calm >= Calm;
  }
  // A minute to change one's mind: any other button than waiting cancels it
  static void Ask(Win w, string what) {
    Log.Write("all downloads are finished: " + what);
    w.Wake();
    w.Later(() => {
      int left = 60;
      var p = Popup.Menu(L.T("after.done"), new[] { new Entry { Icon = "\uE711", Text = L.T("cancel"), Do = () => { } } });
      p.Text = L.T("after.wait." + what, left);
      w.Show(p);

      var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
      t.Tick += (s, e) => {
        if (w.Pop != p) { t.Stop(); w.Toast(L.T("after.stopped")); return; }
        if (--left > 0) { p.Say(L.T("after.wait." + what, left)); return; }
        t.Stop();
        w.ClosePop();
        Power.Do(what);
      };
      t.Start();
    });
  }
}
}
