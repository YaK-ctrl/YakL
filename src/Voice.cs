// BETA, not heard with a real screen reader yet. For people who listen to the screen: Narrator, NVDA or JAWS says what is chosen.
// The pages are drawn by the launcher itself, a screen reader sees nothing in them, so the words are handed over to it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;

namespace YakL {

static class Voice {
  [DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint what, uint a, out int value, uint b);
  public static Action<Win, string> Out = Tell;      // tests listen here
  static string head = "", item = "";
  static DispatcherTimer timer;
  static int left;

  // Narrator does not raise the flag that the others raise
  public static bool Wanted() {
    if (Ui.Still) return false;
    try {
      int on;
      if (SystemParametersInfoW(0x46, 0, out on, 0) && on != 0) return true;
      var l = Process.GetProcessesByName("Narrator");
      foreach (var p in l) p.Dispose();
      return l.Length > 0;
    } catch (Exception e) { Log.Error("screen reader", e); return false; }
  }
  // Parts of a phrase: no empty ones, no arrows and icons
  public static string Join(params string[] parts) {
    return string.Join(", ", parts.Select(s => Regex.Replace(s ?? "", @"[\uE000-\uF8FF›✕✓·◂▸]+", " ")).Select(s => Regex.Replace(s, @"\s+", " ").Trim())
        .Where(s => s != ""));
  }
  public static string Of(Entry e, bool off) {
    string state = e.Check != null ? (e.Check() ? L.T("voice.on") : off ? L.T("voice.off") : "") : e.Value != null ? e.Value() : "";
    return Join(e.Text, state, e.Help);
  }
  // What is written on a button
  public static string Words(object o) {
    var t = o as TextBlock;
    if (t != null) return Join(t.Text);
    var b = o as Decorator;
    if (b != null) return Words(b.Child);
    var p = o as Panel;
    return p == null ? "" : Join(p.Children.Cast<object>().Select(Words).ToArray());
  }
  // The name of the page is said once, then only what is chosen in it
  public static string Next(Win w) {
    string h = "", s = "";
    if (w.Pop != null) { h = w.Pop.Heading; s = w.Pop.Voice; }
    else if (w.TopScreen != null) { h = w.TopScreen.Heading; s = w.OnTop ? w.TopVoice : w.TopScreen.Voice; }
    if (h == head && s == item) return "";
    string r = h == head ? s : Join(h, s);
    head = h;
    item = s;
    return r;
  }
  public static void Forget() { head = item = ""; }
  // A list may need a moment until it is read
  public static void Soon(Win w) {
    if (!Settings.Bool("voice")) return;
    left = 12;
    if (Ui.Still) { Look(w); return; }
    if (timer == null) { timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; timer.Tick += (s, e) => Look(w); }
    timer.Start();
  }
  static void Look(Win w) {
    if (--left <= 0 && timer != null) timer.Stop();
    try { string s = Next(w); if (s != "") Out(w, s); } catch (Exception e) { Log.Error("voice", e); if (timer != null) timer.Stop(); }
  }
  public static void Say(Win w, string s) { if (Settings.Bool("voice")) try { Out(w, Join(s)); } catch (Exception e) { Log.Error("voice", e); } }
  static void Tell(Win w, string s) {
    if (Ui.Still) return;
    var p = UIElementAutomationPeer.FromElement(w) ?? UIElementAutomationPeer.CreatePeerForElement(w);
    if (p != null) p.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, s, "yakl");
  }
}
}