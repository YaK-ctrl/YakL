// Battle.net: its games are written in "Installed apps", and those that are not, in its own file product.db.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace YakL {

class BattleNetStore : IStore {
  public string Id { get { return "battlenet"; } }
  public string Name { get { return "Battle.net"; } }

  // name of the game in the files of Battle.net, the code that starts it, its title
  static readonly string[] Products = {
    "wow|WoW|World of Warcraft", "wow_classic|WoW_wow_classic|World of Warcraft Classic", "diablo3|D3|Diablo III",
    "fenris|Fen|Diablo IV", "fen|Fen|Diablo IV", "osi|OSI|Diablo II: Resurrected", "anbs|ANBS|Diablo Immortal", "d1|D1|Diablo",
    "s1|S1|StarCraft", "s2|S2|StarCraft II", "hs_beta|WTCG|Hearthstone", "heroes|Hero|Heroes of the Storm",
    "prometheus|Pro|Overwatch", "w3|W3|Warcraft III: Reforged", "w1|W1|Warcraft: Orcs & Humans",
    "w2|W2|Warcraft II: Battle.net Edition", "w1r|W1R|Warcraft: Remastered", "w2r|W2R|Warcraft II: Remastered",
    "gryphon|GRY|Warcraft Rumble", "rtro|RTRO|Blizzard Arcade Collection", "viper|VIPR|Call of Duty: Black Ops 4",
    "odin|ODIN|Call of Duty: Modern Warfare", "lazarus|LAZR|Call of Duty: Modern Warfare 2 Campaign Remastered",
    "zeus|ZEUS|Call of Duty: Black Ops Cold War", "fore|FORE|Call of Duty: Vanguard", "auks|AUKS|Call of Duty",
    "pinta|PNTA|Call of Duty: Modern Warfare III", "wlby|WLBY|Crash Bandicoot 4: It's About Time",
    "aris|ARIS|DOOM: The Dark Ages", "scorpio|SCOR|Sea of Thieves", "arkansas|ARK|The Outer Worlds 2",
    "libra|LBRA|Tony Hawk's Pro Skater 3 + 4", "aqua|AQUA|Avowed"
  };
  // "s2_engb" is the English StarCraft II. Null for parts of Battle.net itself and for games not known here
  public static string[] Product(string uid) {
    string bare = Regex.Replace(uid, "_[a-z]{4}$", "", Rx.Any);
    var all = Products.Select(x => x.Split('|')).ToList();
    return all.FirstOrDefault(x => x[0].Equals(uid, StringComparison.OrdinalIgnoreCase))
        ?? all.FirstOrDefault(x => x[0].Equals(bare, StringComparison.OrdinalIgnoreCase));
  }

  // ---------- product.db ----------
  // Protocol buffers: a number of a field, then its value. A value is a number, or bytes that may hold fields again
  static ulong Number(byte[] b, ref int i) {
    ulong v = 0;
    for (int s = 0; s < 64; s += 7) {
      if (i >= b.Length) throw new InvalidDataException("cut off");
      byte x = b[i++];
      v |= (ulong)(x & 127) << s;
      if (x < 128) break;
    }
    return v;
  }
  static List<KeyValuePair<ulong, object>> Fields(byte[] b) {
    var r = new List<KeyValuePair<ulong, object>>();
    int i = 0;
    while (i < b.Length) {
      ulong tag = Number(b, ref i), kind = tag & 7;
      object v = null;
      if (kind == 0) v = Number(b, ref i);
      else if (kind == 1 || kind == 5) i += kind == 1 ? 8 : 4;
      else if (kind == 2) {
        ulong n = Number(b, ref i);
        if (n > (ulong)(b.Length - i)) throw new InvalidDataException("cut off");
        var part = new byte[(int)n];
        Buffer.BlockCopy(b, i, part, 0, part.Length);
        i += part.Length;
        v = part;
      } else throw new InvalidDataException("unknown kind " + kind);
      r.Add(new KeyValuePair<ulong, object>(tag >> 3, v));
    }
    return r;
  }
  static byte[] Part(byte[] b, ulong field) {
    return b == null ? null : Fields(b).Where(x => x.Key == field).Select(x => x.Value as byte[]).FirstOrDefault(x => x != null);
  }
  static string Word(byte[] b) { return b == null ? "" : Encoding.UTF8.GetString(b); }
  // name of the product -> its folder. A game that is still being downloaded for the first time is left out
  public static Dictionary<string, string> Places(byte[] db) {
    var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var x in Fields(db)) {
      var one = x.Value as byte[];
      if (x.Key != 1 || one == null) continue;
      string uid = Word(Part(one, 1)), dir = Known.Full(Word(Part(Part(one, 3), 1)));
      var state = Part(Part(one, 4), 1);
      bool half = state != null && Fields(state).Any(f => f.Key == 1 && f.Value is ulong && (ulong)f.Value == 0);
      if (uid != "" && dir != "" && !half) r[uid] = dir;
    }
    return r;
  }
  static Dictionary<string, string> Places() {
    string f = Path.Combine(Known.ProgramData, @"Battle.net\Agent\product.db");
    try { if (File.Exists(f)) return Places(File.ReadAllBytes(f)); } catch (Exception e) { Log.Error("product.db", e); }
    return new Dictionary<string, string>();
  }

  // ---------- games ----------
  // All kinds of World of Warcraft share one folder, each has its own folder inside
  static string Own(string[] product, string dir) {
    string sub = product == null ? "" : product[0] == "wow" ? "_retail_" : product[0] == "wow_classic" ? "_classic_" : "";
    return sub != "" && Directory.Exists(Path.Combine(dir, sub)) ? Path.Combine(dir, sub) : dir;
  }
  static string Client() {
    string at = Uninstall.Key + @"\Battle.net", dir = Known.Full(Reg.Get(at, "InstallLocation"));
    string f = dir == "" ? "" : Path.Combine(dir, "Battle.net.exe");
    return File.Exists(f) ? f : "";
  }
  public IEnumerable<Game> Scan() {
    var r = new List<Game>();
    string client = Client();
    Action<string, string, string, string> add = (uid, name, dir, exe) => {
      if (!Directory.Exists(dir)) return;
      var p = Product(uid);
      dir = Own(p, dir);
      if (r.Any(g => g.Dir.Equals(dir, StringComparison.OrdinalIgnoreCase))) return;
      var g_ = new Game { Id = "battlenet:" + uid, Store = Id, Name = name != "" ? name : p[2], Dir = dir };
      if (p != null && client != "") {
        g_.Exe = client;
        g_.Args = "--exec=\"launch " + p[1] + "\"";
      } else {
        g_.Exe = exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe) ? exe : Folders.GuessExe(dir);
        if (g_.Exe == null) return;
      }
      r.Add(g_);
    };
    foreach (string k in Uninstall.Keys((n, u) => u.IndexOf("Battle.net", StringComparison.OrdinalIgnoreCase) >= 0
        && u.Contains("--uid="))) {
      string at = Uninstall.Key + "\\" + k, uid = Regex.Match(Reg.Get(at, "UninstallString"), @"--uid=([\w.-]+)").Groups[1].Value;
      string name = Reg.Get(at, "DisplayName");
      if (name == "" || uid == "" || uid == "battle.net") continue;
      add(uid, name, Known.Full(Reg.Get(at, "InstallLocation")), Known.Full(Reg.Get(at, "DisplayIcon").Split(',')[0]));
    }
    foreach (var x in Places()) if (Product(x.Key) != null) add(x.Key, "", x.Value, "");
    return r;
  }

  // ---------- start ----------
  static int Clients() {
    var l = Process.GetProcessesByName("Battle.net");
    foreach (var p in l) p.Dispose();
    return l.Length;
  }
  static void Open(string exe, string args) {
    Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
  }
  // While Battle.net itself is opening it forgets which game was asked for. So it is opened first and asked a little later.
  // False: nothing special is needed, start as usual
  public static bool Launch(string exe, string args) {
    if (!Path.GetFileName(exe).Equals("Battle.net.exe", StringComparison.OrdinalIgnoreCase) || Clients() > 0) return false;
    Open(exe, "");
    new Thread(() => {
      try {
        for (int k = 0; k < 40 && Clients() < 5; k++) Thread.Sleep(1000);      // it is ready when all its helpers are there
        Thread.Sleep(5000);
        Open(exe, args);
      } catch (Exception e) { Log.Error("battle.net", e); }
    }) { IsBackground = true, Name = "battle.net" }.Start();
    return true;
  }
}
}