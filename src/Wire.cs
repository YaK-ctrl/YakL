// BETA. Talks to the YouTube window: where the video stands, and "show it in the corner". The browser itself offers this
// connection. It goes through a private pipe between two programs: there is no port that another program could use.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace YakL {

class Wire {
  AnonymousPipeServerStream to, from;
  readonly object gate = new object(), turn = new object();
  readonly Dictionary<int, object> answers = new Dictionary<int, object>();
  int number;
  volatile bool dead;
  string session = "";
  public Process Start(string exe, string args) {
    to = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
    from = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
    Process p;
    try {
      p = Process.Start(new ProcessStartInfo(exe, args + " --remote-debugging-pipe --remote-debugging-io-pipes="
          + to.GetClientHandleAsString() + "," + from.GetClientHandleAsString()) { UseShellExecute = false });
    } finally { to.DisposeLocalCopyOfClientHandle(); from.DisposeLocalCopyOfClientHandle(); }
    new Thread(Listen) { IsBackground = true, Name = "browser" }.Start();
    return p;
  }
  // Messages follow one another, a zero byte stands between them
  void Listen() {
    try {
      var b = new byte[65536];
      var m = new MemoryStream();
      while (true) {
        int n = from.Read(b, 0, b.Length);
        if (n <= 0) break;
        for (int k = 0; k < n; k++) {
          if (b[k] != 0) { m.WriteByte(b[k]); if (m.Length > 32 << 20) m.SetLength(0); continue; }
          string s = Encoding.UTF8.GetString(m.ToArray());
          m.SetLength(0);
          object o = null;
          try { o = J.Parse(s); } catch (ArgumentException) { }
          int id = (int)J.Num(o, "id");
          if (id > 0) lock (gate) { if (answers.ContainsKey(id)) answers[id] = o; Monitor.PulseAll(gate); }
        }
      }
    } catch (Exception e) { if (!(e is IOException || e is ObjectDisposedException)) Log.Error("browser pipe", e); }
    dead = true;
    lock (gate) Monitor.PulseAll(gate);
  }
  object Ask(string what, Dictionary<string, object> with, string where, int ms) {
    if (dead) return null;
    int id = Interlocked.Increment(ref number);
    var q = new Dictionary<string, object> { { "id", id }, { "method", what }, { "params", with } };
    if (where != "") q["sessionId"] = where;
    byte[] b = Encoding.UTF8.GetBytes(J.Text(q) + "\0");
    lock (gate) answers[id] = null;
    try { to.Write(b, 0, b.Length); to.Flush(); } catch (Exception) { dead = true; return null; }
    var until = DateTime.UtcNow.AddMilliseconds(ms);
    lock (gate) {
      while (answers[id] == null && !dead) {
        int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
        if (left <= 0 || !Monitor.Wait(gate, left)) break;
      }
      object r = answers[id];
      answers.Remove(id);
      return r;
    }
  }
  static Dictionary<string, object> With(params object[] a) {
    var d = new Dictionary<string, object>();
    for (int k = 0; k < a.Length; k += 2) d[(string)a[k]] = a[k + 1];
    return d;
  }
  // Runs a line of script in the page and returns its text answer, null when there is none. Slow: call from the background
  public string Run(string script, int ms = 2500) {
    lock (turn) {
      for (int k = 0; k < 2; k++) {
        if (session == "") {
          foreach (object t in J.List(Ask("Target.getTargets", With(), "", ms), "result", "targetInfos")) {
            if (J.Str(t, "type") != "page") continue;
            session = J.Str(Ask("Target.attachToTarget", With("targetId", J.Str(t, "targetId"), "flatten", true), "", ms),
                "result", "sessionId");
            break;
          }
          if (session == "") return null;
        }
        object r = Ask("Runtime.evaluate", With("expression", script, "userGesture", true, "awaitPromise", true, "returnByValue",
            true), session, ms);
        if (r != null && J.Get(r, "error") == null) return J.Get(r, "result", "result", "value") as string;
        session = "";      // another page has opened in the meantime
      }
      return null;
    }
  }
  public void Close() { dead = true; try { to.Dispose(); from.Dispose(); } catch (Exception) { } }
}
}
