// Games that are not installed now: from Steam those that were played before, from Epic all that are owned.
// Names come from the files of these programs, without the internet.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace YakL {

// What Steam knows about games: name and type. It has kept this in three different ways over the years
static class SteamInfo {
  // id -> name, type
  public static Dictionary<string, string[]> Read(string cache, HashSet<string> wanted) {
    var r = new Dictionary<string, string[]>();
    string dir = Path.Combine(cache, "appinfo"), old = Path.Combine(cache, "appinfo.vdf");
    var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "appinfo_*.vdf") : File.Exists(old) ? new[] { old }
        : new string[0];
    foreach (string f in files)
      try {
        using (var b = new BinaryReader(new FileStream(f, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete)))
          if (b.BaseStream.Length > 40) One(b, wanted, r);
      } catch (Exception e) { Log.Error("steam list " + Path.GetFileName(f), e); }
    return r;
  }
  static void One(BinaryReader b, HashSet<string> wanted, Dictionary<string, string[]> r) {
    uint kind = b.ReadUInt32();
    b.ReadUInt32();
    if (kind == 0x0756442A) Piece(b, wanted, r);
    else if (kind >= 0x07564427 && kind <= 0x07564429) Whole(b, (int)(kind & 0xF), wanted, r);
    else throw new InvalidDataException("unknown kind " + kind.ToString("x8"));
  }
  static string[] Words(BinaryReader b, int n) {
    if (n < 0 || n > 1000000) throw new InvalidDataException("too many words");
    var r = new string[n];
    var l = new List<byte>();
    for (int k = 0; k < n; k++) {
      l.Clear();
      for (byte c = b.ReadByte(); c != 0; c = b.ReadByte()) l.Add(c);
      r[k] = Encoding.UTF8.GetString(l.ToArray());
    }
    return r;
  }
  static void Take(string id, byte[] data, string[] words, Dictionary<string, string[]> r) {
    try {
      var c = Bin.Read(data, words)["appinfo"];
      c = c == null ? null : c["common"];
      if (c != null && c["name"] != null)
        r[id] = new[] { c["name"].Str.Trim(), c["type"] == null ? "" : c["type"].Str.ToLowerInvariant() };
    } catch (Exception e) { if (!(e is InvalidDataException || e is ArgumentException || e is IndexOutOfRangeException)) throw; }
  }
  // Since the end of 2026: 256 small files. Header, a table of games, the words, then the data of every game after its checksum
  static void Piece(BinaryReader b, HashSet<string> wanted, Dictionary<string, string[]> r) {
    b.BaseStream.Position = 16;
    int n = b.ReadInt32(), row = b.ReadInt32(), words = b.ReadInt32(), size = b.ReadInt32();
    if (n == 0) return;
    if (n < 0 || n > 100000 || row < 12 || row > 4096 || size < 0) throw new InvalidDataException("strange header");
    var at = new List<int[]>();
    for (int k = 0; k < n; k++) {
      b.BaseStream.Position = 44 + (long)k * row;
      int id = b.ReadInt32(), from = b.ReadInt32(), len = b.ReadInt32();
      if (wanted.Contains(id.ToString())) at.Add(new[] { id, from, len });
    }
    if (at.Count == 0) return;
    long names = 44 + (long)n * row;
    b.BaseStream.Position = names;
    var w = Words(b, words);
    foreach (var x in at) {
      if (x[1] < 0 || x[2] < 21 || x[2] > 1 << 24) continue;
      b.BaseStream.Position = names + size + x[1] + 20;
      Take(x[0].ToString(), b.ReadBytes(x[2] - 20), w, r);
    }
  }
  // Before: one big file. Only the wanted games are read, the rest is jumped over
  static void Whole(BinaryReader b, int version, HashSet<string> wanted, Dictionary<string, string[]> r) {
    string[] w = null;
    if (version == 9) {
      long at = b.ReadInt64(), back = b.BaseStream.Position;
      b.BaseStream.Position = at;
      w = Words(b, b.ReadInt32());
      b.BaseStream.Position = back;
    }
    int head = version == 7 ? 40 : 60;
    while (true) {
      uint id = b.ReadUInt32();
      if (id == 0) return;
      int size = b.ReadInt32();
      long next = b.BaseStream.Position + size;
      if (size < head || next > b.BaseStream.Length) throw new InvalidDataException("strange size");
      if (wanted.Contains(id.ToString())) { b.BaseStream.Position += head; Take(id.ToString(), b.ReadBytes(size - head), w, r); }
      b.BaseStream.Position = next;
    }
  }
}

static class Away {
  public static List<Game> Find(string root) {
    var r = new List<Game>();
    if (root == "" || !Directory.Exists(root)) return r;
    var here = new HashSet<string>(SteamStore.Libraries(root).Select(x => Path.Combine(x, "steamapps")).Where(Directory.Exists)
        .SelectMany(x => Directory.GetFiles(x, "appmanifest_*.acf")).Select(x => Path.GetFileNameWithoutExtension(x)
            .Substring(12)));
    var times = SteamStore.Times(root);
    var want = new HashSet<string>(times.Where(x => (x.Value[0] > 0 || x.Value[1] > 0) && !here.Contains(x.Key))
        .Select(x => x.Key));
    foreach (var x in SteamInfo.Read(Path.Combine(root, "appcache"), want)) {
      if (x.Value[1] != "game" || x.Value[0] == "" || SteamStore.IsProgram(x.Key)) continue;
      r.Add(new Game {
        Id = "steam:" + x.Key, Store = "steam", SteamId = x.Key, Name = x.Value[0], Uri = "steam://install/" + x.Key,
        StoreSeconds = times[x.Key][0] * 60, StoreLast = times[x.Key][1]
      });
    }
    return r.OrderByDescending(g => g.StoreLast).ThenByDescending(g => g.StoreSeconds).ToList();
  }
  static bool Steam { get { return Stores.On("steam") && SteamStore.Root != ""; } }
  public static bool Any { get { return Steam || EpicMore.Any; } }
  public static ListPage Page(Win w) {
    return new ListPage(w, L.T("away.title"), L.T("away.none"), 0, () => {
      var l = Steam ? Find(SteamStore.Root) : new List<Game>();
      var r = l.Select(x => new Line {
        Game = x, Title = x.Name, Side = L.T("away.install"),
        Note = (x.Played >= 60 ? L.Hours(x.Played) + "   ·   " : "") + L.Ago(x.LastTime),
        Do = () => Room.Install(w, x)
      }).ToList();
      r.AddRange(EpicMore.Away().Select(EpicMore.Row));
      return new Sheet { Under = r.Count == 0 ? "" : L.T("away.under", r.Count), Lines = r };
    });
  }
}
}
