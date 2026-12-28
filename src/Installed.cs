// The line in "Installed apps" of Windows, and removing the launcher. The launcher is one file without an installer, so it does both itself.
//   YakL.exe --uninstall           Windows asks for this: a small window with a question
//   <copy>.exe --remove <exe> [--wipe]   a copy in the temporary folder deletes the program after it has closed
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace YakL {

static class Installed {
  public static string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppInfo.Name;
  static string Command(string exe) { return "\"" + exe + "\" --uninstall"; }
  // A portable copy, a copy with its own data folder and a copy in a temporary folder are not installed
  public static bool Can {
    get { return !Paths.Given && !Folders.Under(Paths.Data, Paths.ExeDir) && !Paths.Fleeting(Paths.Exe); }
  }
  public static Dictionary<string, object> Values(string exe, long bytes) {
    var r = new Dictionary<string, object> {
      { "DisplayName", AppInfo.Name }, { "DisplayVersion", AppInfo.Version }, { "DisplayIcon", exe },
      { "InstallLocation", Path.GetDirectoryName(exe) }, { "UninstallString", Command(exe) },
      { "NoModify", 1 }, { "NoRepair", 1 }, { "EstimatedSize", (int)(bytes / 1024) }
    };
    if (Updates.Can) r["URLInfoAbout"] = "https://github.com/" + AppInfo.Repo;
    return r;
  }
  public static void Refresh() {
    if (Test.NoDialogs || !Can) return;
    try {
      if (!Settings.Bool("inWindows")) { Remove(Paths.Exe); return; }
      var want = Values(Paths.Exe, new FileInfo(Paths.Exe).Length);
      using (var k = Registry.CurrentUser.CreateSubKey(Key))
        foreach (var x in want) if (!x.Value.Equals(k.GetValue(x.Key))) k.SetValue(x.Key, x.Value);
    } catch (Exception e) { Log.Error("installed apps", e); }
  }
  // The line of another copy of the launcher stays
  public static void Remove(string exe) {
    using (var k = Registry.CurrentUser.OpenSubKey(Key)) if (k == null || !Command(exe).Equals(k.GetValue("UninstallString") as string, StringComparison.OrdinalIgnoreCase)) return;
    Registry.CurrentUser.DeleteSubKeyTree(Key, false);
  }
}

static class Remover {
  // In the launcher, with a controller
  public static void Offer(Win w) {
    Action<bool> go = wipe => {
      if (Runner.Now != null) { w.Toast(L.T("saves.running")); return; }
      if (Test.NoDialogs) return;
      if (Begin(wipe)) w.Close(); else w.Toast(L.T("oops"));
    };
    var p = Popup.Menu(L.T("remove.title"), new[] {
      new Entry { Text = L.T("cancel"), Do = () => { } },
      new Entry { Text = L.T("remove.keep"), Do = () => go(false) },
      new Entry { Text = L.T("remove.all"), Do = () => w.Show(Popup.Ask(L.T("remove.all"), L.T("remove.all.ask"), L.T("remove"), () => go(true))) }
    });
    p.Text = L.T("remove.text");
    w.Show(p);
  }
  // The copy is started first: if it cannot start, nothing has been touched yet
  public static bool Begin(bool wipe) {
    try {
      string copy = Path.Combine(Path.GetTempPath(), AppInfo.Name + "-remove-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
      File.Copy(Paths.Exe, copy);
      using (Process.Start(new ProcessStartInfo(copy, Paths.Extra + "--remove " + Paths.Quote(Paths.Exe) + (wipe ? " --wipe" : "")) { UseShellExecute = false })) { }
      Autostart.On = false;
      Links.RemoveAll();
      Installed.Remove(Paths.Exe);
      AsXbox.Unhide();
      return true;
    } catch (Exception e) { Log.Error("remove", e); return false; }
  }
  // Only a file that is this program
  public static bool Ours(string exe) {
    try { return File.Exists(exe) && FileVersionInfo.GetVersionInfo(exe).ProductName == AppInfo.Name; } catch (IOException) { return false; }
  }
  // In the copy. Returns true when the program is gone
  public static bool Finish(string exe, bool wipe, string name, int seconds) {
    if (!Ours(exe)) return false;
    var till = DateTime.UtcNow.AddSeconds(seconds);
    bool told = false, gone = false;
    while (!gone && DateTime.UtcNow < till) {
      EventWaitHandle show;
      if (!told && EventWaitHandle.TryOpenExisting(@"Local\" + name + "-show", out show))
        using (show) { Order.Put(Order.Close); show.Set(); told = true; }
      try { File.Delete(exe); gone = !File.Exists(exe); } catch (UnauthorizedAccessException) { } catch (IOException) { }
      if (!gone) Thread.Sleep(300);
    }
    if (!gone) return false;
    foreach (string f in new[] { exe + ".old", exe + ".new" }) try { File.Delete(f); } catch { }
    try {
      string dir = Path.GetDirectoryName(exe);
      if (Path.GetFileName(dir) == AppInfo.Name && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
    } catch { }
    if (wipe && !Paths.Given) Wipe(Paths.Data, true);
    return true;
  }
  // What can be downloaded again is deleted, everything else goes to the Recycle Bin: play time and copies of saves are precious
  public static void Wipe(string data, bool bin) {
    if (!Directory.Exists(data) || Path.GetFileName(data) != AppInfo.Name) return;
    try { Directory.Delete(Path.Combine(data, "cache"), true); } catch { }
    try {
      if (!bin) Directory.Delete(data, true);
      else
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(data, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    } catch { }
  }

  // ---------- small windows: the launcher itself is not running ----------
  static Window Small(string text, StackPanel under) {
    var s = new StackPanel { Margin = new Thickness(30, 24, 30, 26), Width = 460 };
    s.Children.Add(Ui.Wrap(text, 17, Theme.Ink, 460));
    s.Children.Add(under);
    return new Window {
      Title = L.T("remove.title"), Background = Theme.Bg, FontFamily = Ui.Font, Content = s, SizeToContent = SizeToContent.WidthAndHeight,
      ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen
    };
  }
  static Button Press(string text, Action a) {
    var b = new Button { Content = text, FontSize = 16, Padding = new Thickness(20, 8, 20, 9), Margin = new Thickness(12, 0, 0, 0) };
    b.Click += (s, e) => a();
    return b;
  }
  static void Begin_() { Settings.Load(); L.Use(Settings.Str("language")); Theme.Apply(); new Application(); }
  // wipe: what the box says when the window closes. Null: cancelled
  public static Window Question(Action<bool?> done) {
    var all = new CheckBox {
      Content = new TextBlock { Text = L.T("remove.box"), TextWrapping = TextWrapping.Wrap, Width = 420, FontSize = 16, Foreground = Theme.Ink },
      Margin = new Thickness(0, 14, 0, 20)
    };
    var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    var under = new StackPanel();
    under.Children.Add(all);
    under.Children.Add(row);
    Window w = null;
    var no = Press(L.T("cancel"), () => { done(null); w.Close(); });
    no.IsCancel = true;
    row.Children.Add(Press(L.T("remove"), () => { done(all.IsChecked == true); w.Close(); }));
    row.Children.Add(no);
    w = Small(L.T("remove.title") + ": " + AppInfo.Name + "\n\n" + L.T("remove.text"), under);
    w.Loaded += (s, e) => no.Focus();
    return w;
  }
  public static int Ask() {
    Begin_();
    bool? wipe = null;
    Question(x => wipe = x).ShowDialog();
    if (wipe == null) return 1602;      // the usual number for "cancelled by the user"
    if (Begin(wipe.Value)) return 0;
    Tell(L.T("oops"), 0);
    return 1;
  }
  static void Tell(string text, int seconds) {
    var row = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
    Window w = null;
    var ok = Press(L.T("close"), () => w.Close());
    ok.IsDefault = ok.IsCancel = true;
    row.Children.Add(ok);
    w = Small(text, row);
    if (seconds > 0) {
      var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
      t.Tick += (s, e) => { t.Stop(); w.Close(); };
      t.Start();
    }
    w.ShowDialog();
  }
  public static int Run(string exe, bool wipe, string name) {
    Begin_();
    bool good = Finish(exe, wipe, name, 30);
    // nobody may be at a keyboard: the good news goes away by itself
    Tell(good ? L.T("remove.done", AppInfo.Name) : L.T("remove.busy", exe), good ? 8 : 0);
    return good ? 0 : 1;
  }
}
}
