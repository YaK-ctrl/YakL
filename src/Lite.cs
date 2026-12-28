// Some stores keep their lists in small sqlite databases. Windows 10 and 11 have sqlite inside (winsqlite3.dll),
// so nothing has to be shipped. A copy of the file is read: the store never notices, and its file stays as it is.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// System libraries are taken only from the folder of Windows: a file with the same name beside the program is not trusted
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace YakL {

static class Lite {
  const string Dll = "winsqlite3.dll";
  const long Most = 400L << 20;
  [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
  static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
  [DllImport(Dll, CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_close_v2(IntPtr db);
  [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
  static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int bytes, out IntPtr q, IntPtr tail);
  [DllImport(Dll, CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_step(IntPtr q);
  [DllImport(Dll, CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_finalize(IntPtr q);
  [DllImport(Dll, CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_column_count(IntPtr q);
  [DllImport(Dll, CallingConvention = CallingConvention.StdCall)] static extern IntPtr sqlite3_column_name(IntPtr q, int n);
  [DllImport(Dll, CallingConvention = CallingConvention.StdCall)] static extern IntPtr sqlite3_column_text(IntPtr q, int n);
  [DllImport(Dll, CallingConvention = CallingConvention.StdCall)] static extern int sqlite3_column_bytes(IntPtr q, int n);

  class Answer { public string Stamp; public DateTime When; public List<Dictionary<string, string>> Rows; }
  static readonly Dictionary<string, Answer> seen = new Dictionary<string, Answer>();

  static byte[] Zero(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }
  static string Read(IntPtr at, int n) {
    if (at == IntPtr.Zero) return "";
    if (n < 0) { n = 0; while (Marshal.ReadByte(at, n) != 0) n++; }
    var b = new byte[n];
    Marshal.Copy(at, b, 0, n);
    return Encoding.UTF8.GetString(b);
  }
  static string Stamp(string f) {
    var i = new FileInfo(f);
    return i.Exists ? i.Length + "@" + i.LastWriteTimeUtc.Ticks : "-";
  }
  static void Copy(string from, string to) {
    using (var a = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
    using (var b = File.Create(to)) a.CopyTo(b);
  }
  // Rows as names and texts. No file, a damaged file or an unknown table: an empty list and a line in the log
  // keep: for so many minutes an old answer is good enough. For big files that change all the time
  public static List<Dictionary<string, string>> Rows(string file, string sql, int keep = 0) {
    var none = new List<Dictionary<string, string>>();
    if (!File.Exists(file) || new FileInfo(file).Length > Most) return none;
    string stamp = Stamp(file) + "|" + Stamp(file + "-wal"), key = file + "|" + sql;
    Answer was;
    lock (seen)
      if (seen.TryGetValue(key, out was) && (was.Stamp == stamp || DateTime.UtcNow < was.When.AddMinutes(keep))) return was.Rows;
    string copy = Path.Combine(Path.GetTempPath(), "yakl-" + Guid.NewGuid().ToString("N") + ".db");
    try {
      Copy(file, copy);
      if (File.Exists(file + "-wal")) Copy(file + "-wal", copy + "-wal");      // the newest changes live here
      var rows = Ask(copy, sql);
      lock (seen) seen[key] = new Answer { Stamp = stamp, When = DateTime.UtcNow, Rows = rows };
      return rows;
    } catch (Exception e) {
      Log.Error("database " + Path.GetFileName(file), e);
      return none;
    } finally {
      foreach (string end in new[] { "", "-wal", "-shm" }) try { File.Delete(copy + end); } catch { }
    }
  }
  static List<Dictionary<string, string>> Ask(string file, string sql) {
    const int readWrite = 2, row = 100, done = 101;
    IntPtr db, q = IntPtr.Zero;
    int code = sqlite3_open_v2(Zero(file), out db, readWrite, IntPtr.Zero);
    try {
      if (code == 0) code = sqlite3_prepare_v2(db, Zero(sql), -1, out q, IntPtr.Zero);
      if (code != 0) throw new InvalidDataException("sqlite " + code);
      var r = new List<Dictionary<string, string>>();
      int n = sqlite3_column_count(q);
      while ((code = sqlite3_step(q)) == row) {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int k = 0; k < n; k++) {
          IntPtr text = sqlite3_column_text(q, k);      // asked before its length: that is the order sqlite wants
          d[Read(sqlite3_column_name(q, k), -1)] = Read(text, sqlite3_column_bytes(q, k));
        }
        r.Add(d);
      }
      if (code != done) throw new InvalidDataException("sqlite " + code);
      return r;
    } finally {
      if (q != IntPtr.Zero) sqlite3_finalize(q);
      if (db != IntPtr.Zero) sqlite3_close_v2(db);
    }
  }
  public static string Of(Dictionary<string, string> row, string name) {
    string s;
    return row.TryGetValue(name, out s) ? s : "";
  }
}
}