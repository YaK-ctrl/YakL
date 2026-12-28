// Why a game crashed, in plain words. Windows writes every crash to its own event log, here it is only read.
using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace YakL {

static class Crash {
  static readonly Regex Overlay = new Regex(@"gameoverlay|rtsshooks|discord_?hook|eosovh|overlay");
  static readonly Regex Mods = new Regex(@"\\(mods?|plugins|bepinex|scripts|melonloader)\\|\.asi$");
  static readonly Regex Hooks = new Regex(@"^(dinput8|version|winhttp|winmm|scripthook.*|vfs)\.dll$");
  static readonly Regex Graphics = new Regex(@"^(ati|amd(xx|vlk|xn|xc|umd|kmd)|nvwgf|nvoglv|igd|d3d1|dxgi|vulkan|dxcore)");

  // Returns the name of the reason: texts are crash.<reason> and crash.<reason>.tip
  public static string Reason(string code, string module, string path, string dir, bool hang, bool gpu, bool memory) {
    code = (code ?? "").ToLowerInvariant();
    if (code.StartsWith("0x")) code = code.Substring(2);
    string m = (module ?? "").ToLowerInvariant(), p = (path ?? "").ToLowerInvariant();
    bool own = p != "" && dir != "" && Folders.Under(p, dir);
    if (memory || code == "c0000017" || code == "c000009a" || code == "c000012d") return "memory";
    if (Overlay.IsMatch(m)) return "overlay";
    if (own && (Mods.IsMatch(p) || Hooks.IsMatch(m))) return "mod";
    if (gpu || code.StartsWith("887a") || Graphics.IsMatch(m)) return "graphics";
    if (code == "c0000006") return "disk";
    if (code == "c0000135" || code == "c0000139" || code == "c000007b" || code == "c0000142") return "files";
    return hang ? "hang" : "game";
  }

  static List<EventRecord> Read(string log, string ids, DateTime from) {
    string time = from.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.000Z", CultureInfo.InvariantCulture);
    string which = string.Join(" or ", ids.Split(',').Select(x => "EventID=" + x));
    var q = new EventLogQuery(log, PathType.LogName, "*[System[(" + which + ") and TimeCreated[@SystemTime>='" + time + "']]]");
    q.ReverseDirection = true;
    var l = new List<EventRecord>();
    using (var r = new EventLogReader(q)) for (var e = r.ReadEvent(); e != null && l.Count < 40; e = r.ReadEvent()) l.Add(e);
    return l;
  }
  static string At(EventRecord e, int k) {
    return k < e.Properties.Count && e.Properties[k].Value != null ? e.Properties[k].Value.ToString() : "";
  }
  // Null: nothing from this folder has crashed since then
  public static string Look(string dir, DateTime from, out string module) {
    module = "";
    string real = Folders.Real(dir);
    foreach (var e in Read("Application", "1000,1002", from)) using (e) {
      bool hang = e.Id == 1002;
      string exe = At(e, hang ? 5 : 10);
      if (e.ProviderName != (hang ? "Application Hang" : "Application Error")) continue;
      if (exe == "" || !Folders.Under(exe, dir) && !Folders.Under(exe, real) || Folders.Tool.IsMatch(Path.GetFileName(exe))) continue;
      bool gpu = false, memory = false;
      try {
        // Nearby notes of Windows: the graphics driver was restarted, or memory ran out
        foreach (var s in Read("System", "4101,2004", (e.TimeCreated ?? DateTime.Now).AddMinutes(-2))) using (s) {
          if (s.Id == 4101) gpu = true;
          if (s.Id == 2004 && s.ProviderName.Contains("Resource-Exhaustion")) memory = true;
        }
      } catch (EventLogException) { }
      if (!hang) module = At(e, 3);
      return Reason(hang ? "" : At(e, 6), module, hang ? "" : At(e, 11), Folders.Under(exe, dir) ? dir : real, hang, gpu, memory);
    }
    return null;
  }
  // Called on a background thread when a game has ended. The note of Windows may come a few seconds late
  public static void After(Win w, Game g, DateTime from) {
    if (g.Dir == "" || !Settings.Bool("crashes")) return;
    try {
      string module = "", why = null;
      for (int k = 0; k < 2 && why == null; k++) {
        if (k > 0) Thread.Sleep(5000);
        why = Look(g.Dir, from, out module);
      }
      if (why == null) return;
      Log.Write("crash: " + g.Title + ", " + why + " " + module);
      w.Later(() => {
        if (Runner.Now != null || w.Pop != null || Dnd.On) return;
        string text = L.T("crash." + why, module) + " " + L.T("crash." + why + ".tip");
        w.Show(Popup.Ask(L.T("crash.title", g.Title), text, L.T("crash.again"), () => w.Play(g), true));
      });
    } catch (Exception e) { Log.Error("crash reason", e); }
  }
}
}
