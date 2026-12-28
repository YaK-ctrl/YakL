// The new Epic program (since 2026) keeps its lists in the user's own folder: what is owned, installed and being downloaded.
// They are only read here.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace YakL {

static class EpicMore {
  static readonly object gate = new object();
  static string Root { get { return Path.Combine(Known.Local, "com.epicgames.eglv2"); } }
  static string Cache { get { return Path.Combine(Root, @"cache\prod"); } }
  public class Own { public string Name = "", App = "", Tag = "", Art = ""; public long When; }
  static string Text_(string f) {
    using (var s = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
        Encoding.UTF8)) return s.ReadToEnd();
  }
  static bool Word(string s) { return Regex.IsMatch(s, @"^[\w.-]{1,80}$"); }
  static string stamp = "";
  static List<Own> owned = new List<Own>();
  static Dictionary<string, StoreInfo> infos = new Dictionary<string, StoreInfo>();
  // Both files are read again only after they have changed
  static void Read() {
    string acc = Path.Combine(Cache, "account"), cat = Path.Combine(Cache, "catalog-cache.json");
    string lib = !Directory.Exists(acc) ? null : Directory.GetDirectories(acc).Select(d => Path.Combine(d, "library-cache.json"))
        .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    if (lib == null || !File.Exists(cat)) { stamp = ""; owned = new List<Own>(); infos = new Dictionary<string, StoreInfo>(); return; }
    string now = lib + File.GetLastWriteTimeUtc(lib).Ticks + "|" + File.GetLastWriteTimeUtc(cat).Ticks + "|" + Known.Local;
    if (now == stamp) return;
    object all = J.Get(J.Parse(Text_(cat)), "items");
    owned = Owned(J.Parse(Text_(lib)), all);
    infos = new Dictionary<string, StoreInfo>();
    var d_ = all as Dictionary<string, object>;
    if (d_ != null) foreach (var x in d_) { object i = J.Get(x.Value, "item"); if (i != null) infos[x.Key] = StoreArt.One(i); }
    stamp = now;
  }
  // Only games: no add-ons, editors and test versions
  public static List<Own> Owned(object lib, object items) {
    var r = new List<Own>();
    foreach (object x in J.List(lib, "items")) {
      string ns = J.Str(x, "appId", "namespaceId"), item = J.Str(x, "appId", "itemId"), app = J.Str(x, "appId", "appName");
      string name = Regex.Replace(J.Str(x, "title"), "[™®©]", "").Trim();
      object c = J.Get(items, item, "item");
      if (c == null || !J.Bool(x, "owned") || J.Get(c, "mainGameItem") != null || name == "" || !Word(ns) || !Word(item) || !Word(app)
          || Regex.IsMatch(name, @"\b(Public Testing|Playtest|Test Server)\b", Rx.Any)) continue;
      if (!J.List(c, "categories").Any(q => J.Str(q, "path") == "games")) continue;
      DateTime t;
      DateTime.TryParse(J.Str(x, "acquisitionDate"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal
          | DateTimeStyles.AssumeUniversal, out t);
      r.Add(new Own {
        Name = name, App = ns + "%3A" + item + "%3A" + app, Tag = app, When = t.Year < 1980 ? 0 : Library.Unix(t),
        Art = J.List(c, "keyImages").Where(q => J.Str(q, "type") == "DieselGameBoxTall").Select(q => J.Str(q, "url"))
            .FirstOrDefault(StoreArt.Good) ?? ""
      });
    }
    return r.GroupBy(x => x.Tag).Select(x => x.First()).ToList();
  }
  public static List<Own> All() {
    lock (gate) { try { Read(); } catch (Exception e) { Log.Error("epic lists", e); } return owned; }
  }
  public static StoreInfo Info(string item) {
    lock (gate) {
      try { Read(); } catch (Exception e) { Log.Error("epic lists", e); }
      StoreInfo r;
      return infos.TryGetValue(item, out r) ? r : null;
    }
  }
  // One line for every change of an installation: the last one is true
  public static List<Game> Installed() {
    string f = Path.Combine(Root, "installations.jsonl");
    return File.Exists(f) ? Installed(Text_(f), All()) : new List<Game>();
  }
  public static List<Game> Installed(string lines, List<Own> names) {
    var last = new Dictionary<string, object>();
    foreach (string s in lines.Split('\n')) {
      if (s.Trim() == "") continue;
      object o;
      try { o = J.Parse(s); } catch (ArgumentException) { continue; } catch (InvalidOperationException) { continue; }
      if (J.Str(o, "artifactId") != "") last[J.Str(o, "artifactId")] = o;
    }
    var r = new List<Game>();
    foreach (var x in last) {
      string ns = J.Str(x.Value, "namespace"), item = J.Str(x.Value, "itemId"), exe = J.Str(x.Value, "launchExecutable");
      string dir = Known.Full(J.Way(x.Value, "dir"));
      if (!J.Bool(x.Value, "complete") || dir == "" || exe == "" || !Word(ns) || !Word(item) || !Word(x.Key)
          || x.Key.StartsWith("UE_") || !Directory.Exists(dir)) continue;
      string at = Known.Full(Path.Combine(dir, exe.Replace('/', '\\').TrimStart('\\')));
      if (!Folders.Under(at, dir)) continue;
      var own = names.FirstOrDefault(n => n.Tag == x.Key);
      r.Add(new Game {
        Id = "epic:" + x.Key, Store = "epic", Name = own == null ? Path.GetFileName(dir) : own.Name, Dir = dir, Exe = at,
        Uri = "com.epicgames.launcher://apps/" + ns + "%3A" + item + "%3A" + x.Key + "?action=launch&silent=true"
      });
    }
    return r;
  }
  static bool On { get { return Settings.Bool("epicMore") && Stores.On("epic"); } }
  public static bool Any { get { return On && Directory.Exists(Root); } }
  // Owned and not on this PC. The newest first
  public static List<Own> Away() {
    if (!Any) return new List<Own>();
    var here = new HashSet<string>(Library.All.Where(g => g.Store == "epic").Select(g => g.Id.Substring(5)));
    return All().Where(x => !here.Contains(x.Tag)).OrderByDescending(x => x.When).ToList();
  }
  public static Line Row(Own x) {
    return new Line {
      Pic = x.Art, Title = x.Name, Note = "Epic Games" + (x.When == 0 ? "" : "   ·   " + L.Date(Library.FromUnix(x.When), true)),
      Side = L.T("away.install"), Do = () => Runner.Store("com.epicgames.launcher://apps/" + x.App + "?action=install")
    };
  }

  // ---------- downloads ----------
  [StructLayout(LayoutKind.Sequential)] struct Std { public long Alloc, End; public uint Links; public byte Del, Dir; }
  [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandleEx(SafeFileHandle h, int c, out Std i, int n);
  // While a file is being written its folder still shows the old size. The file itself knows better: the forty newest are asked
  static long Got(string dir) {
    if (dir == "" || !Directory.Exists(dir)) return 0;
    long sum = 0;
    int k = 0;
    foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories)
        .Where(f => f.FullName.IndexOf("\\.egstore\\", StringComparison.OrdinalIgnoreCase) < 0).OrderByDescending(f => f.LastWriteTimeUtc)) {
      long n = f.Length;
      if (k++ < 40)
        try {
          using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
            Std i;
            if (GetFileInformationByHandleEx(s.SafeFileHandle, 1, out i, Marshal.SizeOf(typeof(Std)))) n = i.End;
          }
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
      sum += n;
    }
    return sum;
  }
  public static List<Load> Downloads() {
    string f = Path.Combine(Root, @"download\queue.json");
    if (!Any || !File.Exists(f)) return new List<Load>();
    try { return Downloads(Text_(f), All()); }
    catch (Exception e) { if (!(e is IOException)) Log.Error("epic downloads", e); return new List<Load>(); }
  }
  public static List<Load> Downloads(string json, List<Own> names) {
    var r = new List<Load>();
    foreach (object o in J.List(J.Parse(json), "operations")) {
      string tag = J.Str(o, "app_id", "appName"), dir = J.Way(o, "dir");
      if (tag == "" || r.Any(x => x.Id == tag)) continue;
      var own = names.FirstOrDefault(n => n.Tag == tag);
      var l = new Load {
        Id = tag, Epic = true, Name = own != null ? own.Name : dir == "" ? tag : Path.GetFileName(dir.TrimEnd('\\')),
        All = J.Num(o, "expected_bytes"), Paused = J.Str(o, "state") != "Active"
      };
      // An update has all the old files in the same folder: how much of it is done cannot be seen
      if (J.Str(o, "kind") == "Install") try { l.Got = Math.Min(l.All, Got(dir)); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
      r.Add(l);
    }
    return r;
  }
}
}
