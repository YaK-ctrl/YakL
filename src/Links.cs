// Windows shortcuts (.lnk): reading the ones a user adds, and making our own on the desktop and in the Start menu.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace YakL {

static class Shortcut {
  [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
  [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
  interface IShellLinkW {
    void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max, IntPtr data, uint flags);
    void GetIDList(out IntPtr list);
    void SetIDList(IntPtr list);
    void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max);
    void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
    void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max);
    void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
    void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max);
    void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
    void GetHotkey(out short key);
    void SetHotkey(short key);
    void GetShowCmd(out int show);
    void SetShowCmd(int show);
    void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max, out int index);
    void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int index);
    void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint reserved);
    void Resolve(IntPtr window, uint flags);
    void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
  }
  const int Max = 2048;
  static string Ask(Action<StringBuilder> get) {
    var b = new StringBuilder(Max);
    try { get(b); } catch (COMException) { return ""; }
    return Environment.ExpandEnvironmentVariables(b.ToString());
  }
  // The program behind a shortcut, whether it is still there or not
  public static string Target(string lnk) {
    object o = new ShellLink();
    try { ((IPersistFile)o).Load(lnk, 0); return Ask(b => ((IShellLinkW)o).GetPath(b, Max, IntPtr.Zero, 0)); }
    finally { Marshal.ReleaseComObject(o); }
  }
  public static string Args(string lnk) {
    object o = new ShellLink();
    try { ((IPersistFile)o).Load(lnk, 0); return Ask(b => ((IShellLinkW)o).GetArguments(b, Max)); }
    finally { Marshal.ReleaseComObject(o); }
  }
  // The same shortcut, its program is in another place now
  public static void Move(string lnk, string target) {
    object o = new ShellLink();
    try {
      ((IPersistFile)o).Load(lnk, 2);
      var l = (IShellLinkW)o;
      string was = Ask(b => l.GetPath(b, Max, IntPtr.Zero, 0));
      int n = 0;
      string icon = Ask(b => l.GetIconLocation(b, Max, out n));
      l.SetPath(target);
      l.SetWorkingDirectory(Path.GetDirectoryName(target));
      if (icon.Equals(was, StringComparison.OrdinalIgnoreCase)) l.SetIconLocation(target, 0);
      ((IPersistFile)o).Save(lnk, true);
    } finally { Marshal.ReleaseComObject(o); }
  }
  public static void Read(string lnk, out string target, out string args, out string work) {
    target = args = work = "";
    object o = null;
    try {
      o = new ShellLink();
      ((IPersistFile)o).Load(lnk, 0);
      var l = (IShellLinkW)o;
      target = Ask(b => l.GetPath(b, Max, IntPtr.Zero, 0));
      args = Ask(b => l.GetArguments(b, Max));
      work = Ask(b => l.GetWorkingDirectory(b, Max));
      if (target != "" && !File.Exists(target)) target = "";
    } catch (Exception e) { Log.Error("shortcut", e); }
    finally { if (o != null) Marshal.ReleaseComObject(o); }
  }
  public static void Write(string lnk, string target, string args, string icon = null) {
    object o = new ShellLink();
    try {
      var l = (IShellLinkW)o;
      l.SetPath(target);
      l.SetArguments(args);
      l.SetWorkingDirectory(Path.GetDirectoryName(target));
      l.SetIconLocation(icon ?? target, 0);
      Directory.CreateDirectory(Path.GetDirectoryName(lnk));
      ((IPersistFile)o).Save(lnk, true);
    } finally { Marshal.ReleaseComObject(o); }
  }
}

// The game that a shortcut asks for. The second start leaves it here for the copy that is already open
static class Order {
  public const string Close = "::close";      // not a game: the launcher is being removed and has to close
  static string Note { get { return Paths.In("play.txt"); } }
  public static void Put(string id) {
    try { File.WriteAllText(Note, id); } catch (Exception e) { Log.Error("order", e); }
  }
  // Null when nothing is asked for. An old note does not start anything
  public static string Take() {
    try {
      if (!File.Exists(Note)) return null;
      bool now = Math.Abs((DateTime.UtcNow - File.GetLastWriteTimeUtc(Note)).TotalSeconds) < 30;
      string id = File.ReadAllText(Note).Trim();
      File.Delete(Note);
      return now && id != "" ? id : null;
    } catch (Exception e) { Log.Error("order", e); return null; }
  }
}

// Our own shortcuts. The launcher is one file without an installer, so it makes them itself when asked
static class Links {
  public static string Desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
      Menu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
  static string At(string dir) { return Path.Combine(dir, AppInfo.Name + ".lnk"); }
  // Only a shortcut to a file with our name is ours: nothing else is changed or deleted
  static bool Ours(string f) {
    try { return File.Exists(f) && Path.GetFileName(Shortcut.Target(f)).Equals(Path.GetFileName(Paths.Exe), StringComparison.OrdinalIgnoreCase); }
    catch (Exception e) { Log.Error("shortcut", e); return false; }
  }
  // Shortcuts of single games lie on the desktop too. They are known by what they start, so they may be renamed
  static List<KeyValuePair<string, string>> Games() {
    var r = new List<KeyValuePair<string, string>>();
    if (Desktop != "" && Directory.Exists(Desktop))
      foreach (string f in Directory.GetFiles(Desktop, "*.lnk")) {
        if (!Ours(f)) continue;
        string a = Shortcut.Args(f);
        if (a.IndexOf("--play ", StringComparison.Ordinal) >= 0) r.Add(new KeyValuePair<string, string>(f, a));
      }
    return r;
  }
  static string Call(Game g) { return Paths.Extra + "--play " + Paths.Quote(g.Id); }
  static List<string> Of(Game g) {
    try { return Games().Where(x => x.Value == Call(g)).Select(x => x.Key).ToList(); }
    catch (Exception e) { Log.Error("shortcut", e); return new List<string>(); }
  }
  public static bool Has(Game g) { return Of(g).Count > 0; }
  public static bool Set(Game g, bool on) {
    if (Test.NoDialogs || Desktop == "") return false;
    try {
      if (!on) { foreach (string f in Of(g)) File.Delete(f); return true; }
      string name = string.Join(" ", g.Title.Split(Path.GetInvalidFileNameChars().Concat(new[] { ' ' }).ToArray(),
          StringSplitOptions.RemoveEmptyEntries)).Trim('.', ' ');
      if (name.Length > 80) name = name.Substring(0, 80).Trim();
      if (name == "") name = AppInfo.Name + " " + Text.Hash(g.Id).ToString("x8");
      // The shortcut that the store made keeps its place
      string to = Path.Combine(Desktop, name + ".lnk");
      for (int n = 2; File.Exists(to); n++)
        to = Path.Combine(Desktop, name + " (" + AppInfo.Name + (n == 2 ? "" : " " + (n - 1)) + ").lnk");
      Shortcut.Write(to, Paths.Exe, Call(g), g.Rom == "" && !g.Client && File.Exists(g.Program) ? g.Program : null);
      return true;
    } catch (Exception e) { Log.Error("shortcut", e); return false; }
  }
  public static bool Has(string dir) { return dir != "" && Ours(At(dir)); }
  public static void Set(string dir, bool on) {
    if (Test.NoDialogs || dir == "") return;
    string f = At(dir);
    try {
      if (!on) { if (Ours(f)) File.Delete(f); }
      else if (!File.Exists(f) || Ours(f)) Shortcut.Write(f, Paths.Exe, Paths.Extra.Trim());
    } catch (Exception e) { Log.Error("shortcut", e); }
  }
  public static void RemoveAll() {
    foreach (string dir in new[] { Desktop, Menu }) if (Has(dir)) Set(dir, false);
    if (Test.NoDialogs) return;
    foreach (var x in Games()) try { File.Delete(x.Key); } catch (Exception e) { Log.Error("shortcut", e); }
  }
  // The launcher was moved to another folder: its shortcuts are corrected
  public static void Refresh() {
    foreach (string dir in new[] { Desktop, Menu }) try {
      if (!Has(dir)) continue;
      string was = Shortcut.Target(At(dir));
      if (!File.Exists(was)) Set(dir, true);
    } catch (Exception e) { Log.Error("shortcut", e); }
    try {
      foreach (var x in Games()) if (!File.Exists(Shortcut.Target(x.Key))) Shortcut.Move(x.Key, Paths.Exe);
    } catch (Exception e) { Log.Error("shortcut", e); }
  }
}
}
