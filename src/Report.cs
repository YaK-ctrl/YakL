// "Copy the details for a bug report": what a developer needs to know, without paths, names of people and folders.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media;

namespace YakL {

static class Report {
  // Only how many, never what is inside
  static readonly string[] Private = { "folders", "emus", "padMaps", "wallpaper", "headsetTool", "windowAt", "monitor", "stores_off" };

  public static string Clean(string s) {
    s = Regex.Replace(s ?? "", @"([a-z]:|\\)\\[^""'|<>\r\n:]*", "<path>", Rx.Any);
    foreach (string name in new[] { Environment.UserName, Environment.MachineName })
      if (name.Length > 2) s = Regex.Replace(s, @"(?<!\w)" + Regex.Escape(name) + @"(?!\w)", "<name>", Rx.Any);
    return s.Length > 300 ? s.Substring(0, 300) + "..." : s;
  }
  // The newest different errors: the same one a hundred times says nothing new
  public static List<string> Errors(IEnumerable<string> log, int most) {
    var r = new List<string>();
    var seen = new HashSet<string>();
    foreach (string s in log.Reverse()) {
      if (s.Length < 26 || s.IndexOf(" ERROR ", StringComparison.Ordinal) != 19) continue;
      if (seen.Add(s.Substring(20))) r.Add(Clean(s));
      if (r.Count >= most) break;
    }
    r.Reverse();
    return r;
  }
  static string Try(Func<string> a) { try { return a(); } catch (Exception e) { return "? " + e.GetType().Name; } }
  public static string Make() {
    var b = new StringBuilder();
    Action<string, Func<string>> say = (name, a) => b.Append(name).Append(": ").Append(Try(a)).Append("\r\n");
    const string nt = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", net = @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full";
    say(AppInfo.Name, () => AppInfo.Version + (Settings.Safe ? ", safe mode" : "") + (Paths.Given ? ", own data folder" : ""));
    say("Windows", () => Reg.Get(nt, "DisplayVersion") + " " + Reg.Get(nt, "CurrentBuild") + "." + Reg.Get(nt, "UBR") + ", .NET "
        + Reg.Get(net, "Release") + ", " + CultureInfo.CurrentUICulture.Name + ", " + L.Code);
    say("PC", () => Math.Round(new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory / 1073741824.0) + " GB, "
        + Environment.ProcessorCount + " threads, graphics level " + (RenderCapability.Tier >> 16));
    say("Screens", () => string.Join(", ", System.Windows.Forms.Screen.AllScreens.Select(x => x.Bounds.Width + "x" + x.Bounds.Height
        + (x.Primary ? " main" : ""))));
    say("Controllers", () => string.Join(", ", Pads.List.Select(x => x.Name + " (" + x.Kind + ")")));
    say("Games", () => string.Join(", ", Library.All.GroupBy(g => g.Store).Select(g => g.Key + " " + g.Count())));
    say("Stores off", () => Settings.Str("stores_off"));
    say("Changed settings", () => string.Join(", ", Settings.Defaults.Where(x => !Private.Contains(x.Key))
        .Where(x => Convert.ToString(Settings.Get(x.Key)) != Convert.ToString(x.Value))
        .Select(x => x.Key + "=" + Clean(Convert.ToString(Settings.Get(x.Key), CultureInfo.InvariantCulture)))));
    say("Folders, emulators", () => Settings.List("folders").Count + ", " + EmuStore.All.Count);
    var l = new List<string>();
    b.Append("Last errors: ").Append(Try(() => {
      string f = Paths.In("log.txt");
      if (File.Exists(f)) l = Errors(File.ReadAllLines(f, Encoding.UTF8), 15);
      return l.Count == 0 ? "none" : "";
    })).Append("\r\n");
    foreach (string s in l) b.Append("  ").Append(s).Append("\r\n");
    return b.ToString();
  }
  public static void Copy(Win w) {
    string s = Make();
    if (Test.NoDialogs) return;
    // another program may be holding the clipboard at this very moment
    for (int k = 0; ; k++)
      try { System.Windows.Clipboard.SetDataObject(s, true); w.Toast(L.T("about.report.done")); return; }
      catch (Exception e) {
        if (k >= 5) { Log.Error("clipboard", e); w.Toast(L.T("oops")); return; }
        Thread.Sleep(60);
      }
  }
}
}