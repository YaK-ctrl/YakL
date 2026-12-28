// A new version that cannot start is replaced by the last one that worked. The user has nothing to do.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace YakL {

static class Guard {
  static string Home { get { return Paths.In("previous"); } }
  static string Good { get { return Path.Combine(Home, AppInfo.Name + ".exe"); } }
  static string Told { get { return Path.Combine(Home, "returned.txt"); } }
  static string Falls { get { return Path.Combine(Home, "falls.txt"); } }
  public static volatile bool Shown;      // the window was really on the screen
  static string Sum(string f) {
    using (var h = SHA256.Create()) using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
      return BitConverter.ToString(h.ComputeHash(s));
  }
  // The program has crashed. The time is remembered
  public static void Fell() {
    try {
      Directory.CreateDirectory(Home);
      File.AppendAllText(Falls, DateTime.UtcNow.Ticks + "\n");
    } catch (Exception e) { Log.Error("guard", e); }
  }
  // Three crashes in ten minutes
  public static bool Many(IEnumerable<string> lines, DateTime now) {
    long t;
    return lines.Count(x => long.TryParse(x, out t) && t <= now.Ticks && now.Ticks - t < TimeSpan.TicksPerMinute * 10) >= 3;
  }
  // bad: how many starts in a row did not live for twenty seconds. The safe mode has its turn first
  public static bool Return(int bad) {
    try {
      if (bad < 3 && !(File.Exists(Falls) && Many(File.ReadAllLines(Falls), DateTime.UtcNow))) return false;
      if (!Settings.Bool("guard") || !Swap(Paths.Exe)) return false;
      Safe.End();
      return true;
    } catch (Exception e) { Log.Error("guard", e); return false; }
  }
  public static void Again() {
    try { using (Process.Start(new ProcessStartInfo(Paths.Exe, Paths.Extra.Trim()) { UseShellExecute = false })) { } }
    catch (Exception e) { Log.Error("guard", e); }
  }
  // Windows lets a running program be renamed inside its folder: it steps aside and another file takes its place
  public static void Step(string from, string exe) {
    string aside = exe + ".old";
    File.Delete(aside);
    File.Move(exe, aside);
    try { File.Move(from, exe); } catch { File.Move(aside, exe); throw; }
  }
  // What the change of files has left. The program that ran before may need a moment to close
  public static void Tidy(string exe) {
    foreach (string f in new[] { exe + ".old", exe + ".new" })
      for (int k = 0; k < 10 && File.Exists(f); k++)
        try { File.Delete(f); } catch (Exception e) { if (k == 9) Log.Error("tidy", e); Thread.Sleep(1000); }
  }
  public static bool Swap(string exe) {
    if (!File.Exists(Good) || Sum(Good) == Sum(exe)) return false;
    File.Copy(Good, exe + ".new", true);
    Step(exe + ".new", exe);
    File.Delete(Falls);
    File.WriteAllText(Told, "");
    Log.Write("this version kept crashing, the previous one is back");
    return true;
  }
  // Ten minutes of work and the window was shown: now this version is the good one
  public static void Begin(int ms) {
    if (!Settings.Bool("guard") || Test.NoDialogs) return;
    new Thread(() => {
      Thread.Sleep(ms);
      while (!Shown) Thread.Sleep(Math.Max(50, ms / 10));
      Remember(Paths.Exe);
    }) { IsBackground = true, Name = "guard" }.Start();
  }
  public static void Remember(string exe) {
    try {
      if (!Settings.Bool("guard")) return;
      Directory.CreateDirectory(Home);
      File.Delete(Falls);
      if (File.Exists(Good) && Sum(Good) == Sum(exe)) return;
      File.Copy(exe, Good + ".new", true);
      File.Delete(Good);
      File.Move(Good + ".new", Good);
      Log.Write("this version works and is kept as the previous one");
    } catch (Exception e) { Log.Error("guard", e); }
  }
  // Said once
  public static bool Tell() {
    try { if (!File.Exists(Told)) return false; File.Delete(Told); return true; } catch (Exception e) { Log.Error("guard", e); return false; }
  }
}
}
