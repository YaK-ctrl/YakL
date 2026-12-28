// Settings. Every row: a switch, a choice or an action, always with a plain explanation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace YakL {

class Setup : Screen {
  public static readonly string[] Pages = { "general", "library", "look", "speed", "pad", "sound", "beta", "about" };
  static readonly string[] Icons = { "\uE713", "\uE8F1", "\uE790", "\uE945", "\uE7FC", "\uE7F5", "\uE9D9", "\uE946" };
  public int Page, Row;
  bool inside;
  List<Entry> rows = new List<Entry>();
  readonly List<Border> left = new List<Border>(), right = new List<Border>();
  readonly StackPanel list = new StackPanel();
  ScrollViewer roll;
  TextBlock live;
  const double LW = 300;
  public string Sought = "";      // not empty: lines from all pages with these words
  public Setup(Win w, int page, int row, string sought = "") : base(w) {
    Page = page; Row = row; Sought = sought; inside = row > 0 || sought != "";
  }
  bool own;      // the chosen line can go back to what it was at first
  public override string[] Hints {
    get {
      var l = new List<string> { "Ok|hint.change", "PrevTab|hint.prev", "NextTab|hint.next", "Search|hint.search", "Back|hint.back" };
      if (own) l.Insert(1, "Menu|hint.default");
      return l.ToArray();
    }
  }
  public override void Open() { Win.Back.Show(null); Win.Back.Strength(.2); Draw(); }
  public override void Fresh() { if (new[] { "library", "pad", "beta" }.Contains(Pages[Page]) || Sought != "") Draw(); }
  // The chosen line stays chosen when lines appear above it: a controller, a folder, a store
  static int Same(List<Entry> old, List<Entry> now, int row) {
    if (row < 0 || row >= old.Count || row < now.Count && now[row].Text == old[row].Text) return row;
    int k = now.FindIndex(e => !e.Head && e.Text == old[row].Text);
    return k >= 0 ? k : row;
  }
  public List<string> Lines { get { return rows.Where(e => !e.Head).Select(e => e.Text).ToList(); } }
  public string Chosen { get { return Row < rows.Count ? rows[Row].Text : ""; } }
  public override string Heading { get { return L.T("settings"); } }
  public override string Voice { get { return !inside || Row >= rows.Count ? L.T("page." + Pages[Page]) : YakL.Voice.Of(rows[Row], true); } }

  void Draw() {
    Children.Clear();
    left.Clear();
    Children.Add(Ui.At(Ui.Say(L.T("settings"), 40, Theme.Ink, true), Win.Side, 40));
    var seek = Ui.Pill(Sought == "" ? "\uE721" : "\uE711", Sought == "" ? L.T("setfind.title") : Sought, 18);
    seek.MaxWidth = 700;
    Ui.Click(seek, () => { if (Sought == "") Seek(); else Unseek(); });
    Children.Add(Ui.At(seek, Win.Side + LW + 20, 46));
    for (int k = 0; k < Pages.Length; k++) {
      int me = k;
      var s = new StackPanel {
        Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 10, 0)
      };
      var i = Ui.Icon(Icons[k], 20, Theme.Ink);
      i.Margin = new Thickness(0, 0, 16, 0);
      s.Children.Add(i);
      s.Children.Add(Ui.Say(L.T("page." + Pages[k]), 21, Theme.Ink));
      var b = new Border {
        Child = s, Width = LW, Height = 56, CornerRadius = new CornerRadius(12), Background = Brushes.Transparent
      };
      Ui.Click(b, () => { inside = false; Go(me); });
      left.Add(b);
      Children.Add(Ui.At(b, Win.Side - 18, 130 + k * 62));
    }
    double was = roll == null ? 0 : roll.VerticalOffset;
    if (roll != null) roll.Content = null;
    roll = new ScrollViewer {
      Content = list, Width = Math.Min(1050, Win.W - Win.Side * 2 - LW - 20), Height = 690,
      VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false
    };
    Children.Add(Ui.At(roll, Win.Side + LW + 20, 126));
    Fill();
    if (was > 0) roll.ScrollToVerticalOffset(was);
  }
  void Go(int page) {
    bool found = Sought != "";
    Sought = "";
    Page = page; Row = 0; rows = new List<Entry>(); roll.ScrollToTop();
    if (found) Draw(); else Fill();
  }
  void Seek() {
    Win.Show(Popup.Input(L.T("setfind.title"), "", s => {
      s = s.Trim();
      if (s == "") return;
      if (Found(s).Count == 0) { Win.Toast(L.T("setfind.none", s)); return; }
      Sought = s; Row = 0; inside = true; rows = new List<Entry>();
      roll.ScrollToTop();
      Draw();
    }));
  }
  void Unseek() { inside = false; Go(Page); }
  // Every word is somewhere in the line. The keyboard may have had the other layout
  public static bool Fits(string text, string ask) {
    string t = Find.Fold(text);
    return new[] { ask, Find.Swap(ask) }.Any(q => Find.Fold(q).Split(' ').Where(x => x != "").All(x => t.Contains(x)));
  }
  List<Entry> Found(string ask) {
    var r = new List<Entry>();
    foreach (string p in Pages) {
      var l = Make(p).Where(e => !e.Head && e.Icon != "live" && Fits(e.Text + " " + e.Help, ask)).ToList();
      if (l.Count == 0) continue;
      r.Add(Head("page." + p));
      r.AddRange(l.OrderBy(e => Fits(e.Text, ask) ? 0 : 1));
    }
    return r;
  }
  // The main lines first, then the rest or a line that opens it
  List<Entry> Main(List<Entry> l) {
    bool all = Settings.Bool("allSettings");
    var r = l.Where(e => !e.Extra || !all && e.Loud).ToList();
    var rest = l.Where(e => e.Extra).ToList();
    int hidden = rest.Count(e => !e.Head && !e.Loud);
    if (all ? rest.Count > 0 : hidden > 0) {
      if (all) {
        if (!rest[0].Head) r.Add(Head("set.rest"));
        r.AddRange(rest);
      }
      r.Add(new Entry {
        Icon = "more", Text = L.T(all ? "set.less" : "set.more"), Help = all ? "" : L.T("set.more.help"),
        Value = () => all ? "" : "+" + hidden, Do = () => More(!all)
      });
    }
    return r.Where((e, k) => !e.Head || k + 1 < r.Count && !r[k + 1].Head && r[k + 1].Icon != "more").ToList();
  }
  void More(bool all) {
    Settings.Quiet("allSettings", all);
    rows = new List<Entry>();
    Fill();
    Row = rows.FindIndex(e => all ? e.Extra && !e.Head : e.Icon == "more");
    Paint();
  }
  void Fill() {
    var old = rows;
    rows = Sought == "" ? Main(Make(Pages[Page])) : Found(Sought);
    Row = Same(old, rows, Row);
    list.Children.Clear();
    right.Clear();
    live = null;
    foreach (var e in rows) {
      if (e.Head) {
        var h = Ui.Say(e.Text, 18, Theme.Dim, true);
        h.Margin = new Thickness(20, 18, 0, 8);
        list.Children.Add(h);
        right.Add(null);
      } else list.Children.Add(Line(e));
    }
    if (Row >= rows.Count) Row = 0;
    while (Row < rows.Count && rows[Row].Head) Row++;
    Paint();
  }
  Border Line(Entry e) {
    var g = new Grid { Margin = new Thickness(20, 12, 20, 13) };
    g.ColumnDefinitions.Add(new ColumnDefinition());
    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
    var s = new StackPanel();
    s.Children.Add(new TextBlock { Text = e.Text, FontSize = Ui.Size(20), TextWrapping = TextWrapping.Wrap });
    if (e.Help != "")
      s.Children.Add(new TextBlock {
        Text = e.Help, FontSize = Ui.Size(16), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 30, 0)
      });
    g.Children.Add(s);
    FrameworkElement v;
    if (e.Check != null) {
      var knob = new Border {
        Width = 20, Height = 20, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Left,
        Margin = new Thickness(4, 0, 4, 0)
      };
      v = new Border {
        Width = 50, Height = 28, CornerRadius = new CornerRadius(14), Child = knob, BorderThickness = new Thickness(2)
      };
    } else v = new TextBlock { FontSize = Ui.Size(18), MaxWidth = 340, TextTrimming = TextTrimming.CharacterEllipsis };
    v.VerticalAlignment = VerticalAlignment.Center;
    Grid.SetColumn(v, 1);
    g.Children.Add(v);
    // Changed by the user: a small mark
    if (e.Key != "")
      g.Children.Add(new Border {
        Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = Theme.Accent, HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-13, Ui.Size(20) * .62, 0, 0)
      });
    var b = new Border { Child = g, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 0, 4), Tag = v };
    int me = right.Count;
    right.Add(b);
    Ui.Click(b, () => {
      inside = true; Row = me; Paint(); Do(Act.Ok);
    }, () => { if (!inside || Row != me) { inside = true; Row = me; Paint(false); } });
    return b;
  }
  void Paint(bool scroll = true) {
    for (int k = 0; k < left.Count; k++) {
      bool here = k == Page && Sought == "";
      left[k].Background = here ? (inside ? Theme.Hover : Theme.Accent) : Brushes.Transparent;
      foreach (var t in ((StackPanel)left[k].Child).Children.OfType<TextBlock>())
        t.Foreground = here && !inside ? Theme.OnAccent : here ? Theme.Ink : Theme.Dim;
    }
    for (int k = 0; k < right.Count; k++) if (right[k] != null) {
      bool on = inside && k == Row;
      var e = rows[k];
      right[k].Background = on ? Theme.Hover : Theme.Panel;
      var g = (Grid)right[k].Child;
      var ts = ((StackPanel)g.Children[0]).Children.OfType<TextBlock>().ToList();
      ts[0].Foreground = Theme.Ink;
      if (ts.Count > 1) ts[1].Foreground = Theme.Dim;
      if (g.Children.Count > 2) g.Children[2].Visibility = Settings.Own(e.Key) ? Visibility.Visible : Visibility.Hidden;
      var sw = right[k].Tag as Border;
      if (sw != null) {
        bool yes = e.Check();
        sw.Background = yes ? Theme.Accent : Brushes.Transparent;
        sw.BorderBrush = yes ? Theme.Accent : Theme.Dim;
        var knob = (Border)sw.Child;
        knob.HorizontalAlignment = yes ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        knob.Background = yes ? Theme.OnAccent : Theme.Dim;
      } else {
        var t = (TextBlock)right[k].Tag;
        string s = e.Value == null ? "" : e.Value();
        t.Text = e.Step != null && on ? "◂  " + s + "  ▸" : s;
        t.Foreground = Theme.Dim;
        if (e.Icon == "live") live = t;
      }
    }
    bool can = inside && Row < rows.Count && rows[Row].Key != "" && Settings.Own(rows[Row].Key);
    if (can != own) { own = can; Win.Hint(); }
    if (!scroll || !inside) return;
    Reveal();
    // A page that has just been built has no sizes yet: the row is shown as soon as it has them
    if (Row < right.Count && right[Row] != null && right[Row].ActualHeight < 1)
      Dispatcher.BeginInvoke((Action)Reveal, DispatcherPriority.Loaded);
  }
  void Reveal() {
    if (inside && Row < right.Count && right[Row] != null)
      right[Row].BringIntoView(new Rect(0, -40, 10, right[Row].ActualHeight + 80));
  }
  public override Size Pull { get { return new Size(0, 110); } }
  public override void Wheel(int d) { roll.ScrollToVerticalOffset(roll.VerticalOffset - d * 110); }
  public override bool Do(Act a) {
    if (a == Act.PrevTab || a == Act.NextTab) {
      Go((Page + Pages.Length + (a == Act.PrevTab ? -1 : 1)) % Pages.Length); return true;
    }
    if (a == Act.Search) { Seek(); return true; }
    if (a == Act.Back && Sought != "") { Unseek(); return true; }
    if (a == Act.Menu) {
      if (own) {
        var x = rows[Row];
        Settings.Clear(x.Key);
        Paint();
        Win.Later(() => Win.Toast(L.T("set.back", x.Text)));      // the window may be drawn again first
      }
      return true;
    }
    if (!inside) {
      if (a == Act.Up || a == Act.Down) Go((Page + Pages.Length + (a == Act.Up ? -1 : 1)) % Pages.Length);
      else if (a == Act.Right || a == Act.Ok) { inside = true; Paint(); } else return a != Act.Back;
      return true;
    }
    if (a == Act.Back) { inside = false; Paint(); return true; }
    if (a == Act.Up || a == Act.Down) {
      int k = Row, d = a == Act.Up ? -1 : 1;
      do k += d;
      while (k >= 0 && k < rows.Count && rows[k].Head);
      if (k >= 0 && k < rows.Count) Row = k;
      else if (a == Act.Up) roll.ScrollToTop();
      Paint();
      return true;
    }
    if (Row >= rows.Count) return true;
    var e = rows[Row];
    if (a == Act.Left || a == Act.Right) {
      if (e.Step != null) {
        e.Step(a == Act.Left ? -1 : 1); if (Win.TopScreen == this) Paint();
      } else if (a == Act.Left) { inside = false; Paint(); }
      return true;
    }
    if (a == Act.Ok) {
      if (e.Do != null) e.Do();
      if (Win.TopScreen != this) return true;
      if (e.Key == "knob" || e.Key == "youtube") Fill(); else Paint();      // their own lines come and go
      return true;
    }
    return true;
  }

  // ---------- kinds of rows ----------
  static Entry Head(string key) { return new Entry { Head = true, Text = L.T(key) }; }
  static Entry Flag(string key, string text = null) {
    text = text ?? "set." + key;
    return new Entry {
      Key = key, Text = L.T(text), Help = L.T(text + ".help"), Check = () => Settings.Bool(key),
      Do = () => Settings.Set(key, !Settings.Bool(key))
    };
  }
  static string Has(string key) { string s = L.T(key); return s == key ? "" : s; }
  // name: how to show a value. Left and right step through, OK opens the whole list
  Entry Choice(string key, IList<string> values, Func<string, string> name, bool number = false) {
    Func<int> at = () => Math.Max(0, values.IndexOf(Settings.Str(key)));
    Action<string> set = v => { if (number) Settings.Set(key, int.Parse(v)); else Settings.Set(key, v); };
    return new Entry {
      Key = key, Text = L.T("set." + key), Help = Has("set." + key + ".help"), Value = () => name(values.Contains(Settings.Str(key))
      ? Settings.Str(key) : values[0]), Step = d => set(values[(at() + values.Count + d) % values.Count]),
      Do = () => Win.Show(Popup.Menu(L.T("set." + key), values.Select(v => new Entry { Text = name(v),
      Check = () => Settings.Str(key) == v, Do = () => set(v) })))
    };
  }
  static Entry Action_(string key, Action a, Func<string> value = null) {
    return new Entry { Text = L.T(key), Help = Has(key + ".help"), Do = a, Value = value ?? (() => "›") };
  }

  // "more": a line that most people never need. It is among all settings, in the search, and always there once it was changed
  List<Entry> Make(string page) {
    var r = new List<Entry>();
    Action<Entry> more = e => {
      e.Extra = true;
      e.Loud |= Settings.Own(e.Key) && !Settings.EffectKeys.Contains(e.Key);
      r.Add(e);
    };
    Func<string, Func<string, string>> by = p => v => L.T(p + "." + v);
    if (page == "general") {
      var langs = L.List;
      r.Add(Choice("language", new[] { "" }.Concat(langs.Select(x => x.Key)).ToList(), v => v == "" ? L.T("lang.auto")
          : langs.First(x => x.Key == v).Value));
      r.Add(Flag("fullscreen"));
      var ms = System.Windows.Forms.Screen.AllScreens;
      if (ms.Length > 1)
        r.Add(Choice("monitor", new[] { "" }.Concat(ms.Select(m => m.DeviceName)).ToList(), v => v == "" ? L.T("monitor.main")
            : v.Replace(@"\\.\DISPLAY", L.T("monitor.n") + " ") + " (" + ms.First(m => m.DeviceName == v).Bounds.Width + "×"
            + ms.First(m => m.DeviceName == v).Bounds.Height + ")"));
      r.Add(Choice("okAction", new[] { "page", "play" }, by("okact")));
      more(Choice("onLaunch", new[] { "minimize", "stay" }, by("launch")));
      more(Flag("bootScreen"));
      more(Flag("readyCheck"));
      more(Flag("thief"));
      more(Choice("idleMinutes", new[] { "0", "3", "5", "10", "30" }, v => v == "0" ? L.T("never") : L.T("time.min", v), true));
      more(Choice("idleDo", new[] { "hide", "saver" }, by("idledo")));
      r.Add(new Entry {
        Text = L.T("set.autostart"), Help = L.T("set.autostart.help"), Check = () => Autostart.On,
        Do = () => Autostart.On = !Autostart.On
      });
      foreach (string d in new[] { "Desk", "Menu" }) {
        string at = d == "Desk" ? Links.Desktop : Links.Menu;
        (d == "Desk" ? new Action<Entry>(r.Add) : more)(new Entry { Text = L.T("set.link" + d), Help = "", Check = () => Links.Has(at), Do = () => Links.Set(at, !Links.Has(at)) });
      }
      if (ms.Length > 1) more(Flag("carry"));
      more(Flag("hotkey"));
      more(Flag("dnd"));
      more(Flag("dndGames"));
      more(Flag("helpMenu"));
      more(Flag("clock24"));
      more(Flag("showHints"));
      r.Add(Action_("set.reset", () => Win.Show(Popup.Ask(L.T("set.reset"), L.T("set.reset.ask"), L.T("set.reset"),
          Settings.Reset))));
    }
    if (page == "library") {
      r.Add(Action_("folders.add", () => { Menus.PickFolder(Win); Fill(); }));
      foreach (string f in Settings.List("folders")) {
        string p = f;
        r.Add(new Entry { Text = p, Help = Directory.Exists(p) ? "" : L.T("folder.missing"), Value = () => L.T("remove"),
            Do = () => {
          Settings.Set("folders", Settings.List("folders").Where(x => x != p).ToArray());
          Win.Toast(L.T("folder.removed", p), L.T("undo"), () => {
            Settings.Set("folders", Settings.List("folders").Concat(new[] { p }).ToArray()); if (Win.TopScreen == this) Fill();
          });
          Fill();
        } });
      }
      r.Add(Action_("add.title", () => Menus.PickFile(Win, false)));
      r.Add(Action_("quick.scan", () => Win.Rescan(true), () => L.T("count.games", Library.Games().Count)));
      r.Add(Head("library.more"));
      r.Add(Action_("played.title", () => Win.Push(Played.Page(Win))));
      r.Add(Action_("disk.title", () => Win.Push(Disk.Page(Win))));
      if (Away.Any) more(Action_("away.title", () => Win.Push(Away.Page(Win))));
      more(Flag("twins"));
      more(Flag("versions"));
      more(Flag("mods"));
      more(Flag("noAsk"));
      more(Flag("epicMore"));
      r.Add(Flag("online"));
      if (L.Code != "en") more(Flag("translate"));
      more(Flag("wishes"));
      more(Flag("calendar"));
      more(Flag("gifts"));
      more(Flag("crashes"));
      more(Flag("music"));
      more(Flag("musicFind"));
      r.Add(Flag("saves"));
      if (Library.Games().Count == 0) r.Add(Flag("demo")); else more(Flag("demo"));
      more(new Entry { Head = true, Text = L.T("library.stores"), Loud = Settings.Str("stores_off") != "" });
      foreach (var s in Stores.All) {
        var st = s;
        if (st.Id == "heroic") continue;      // a beta, it has its own switch
        more(new Entry {
          Text = st.Name, Help = L.T("library.found", Library.All.Count(g => g.Store == st.Id)), Check = () => Stores.On(st.Id),
          Do = () => Stores.Toggle(st.Id), Loud = !Stores.On(st.Id)
        });
      }
      more(new Entry {
        Text = L.T("store.folder"), Help = L.T("library.found", Library.All.Count(g => g.Store == "folder")),
        Check = () => Stores.On("folder"), Do = () => Stores.Toggle("folder"), Loud = !Stores.On("folder")
      });
      var hid = Library.Hidden;
      if (hid.Count > 0) {
        r.Add(Head("library.hidden"));
        foreach (var x in hid) {
          var g = x;
          r.Add(new Entry { Text = g.Title, Help = Stores.NameOf(g.Store), Value = () => L.T("putback"), Do = () => {
            g.Hidden = false; Library.Keep(g); Fill();
          } });
        }
      }
    }
    if (page == "look") {
      var th = Theme.All;
      r.Add(Choice("theme", th.Select(t => t.Id).ToList(), v => Theme.NameOf(th.First(t => t.Id == v))));
      r.Add(Choice("accent", Theme.Accents, v => L.T("accent." + (v == "" ? "theme" : v.TrimStart('#')))));
      r.Add(Choice("tile", new[] { "small", "medium", "large" }, by("tile")));
      r.Add(Choice("backdrop", new[] { "game", "picture", "plain" }, by("backdrop")));
      r.Add(Action_("set.wallpaper", () => {
        Menus.OpenFile(Win, L.T("pick.picture"), "*.jpg;*.jpeg;*.png", f => {
          Settings.Set("wallpaper", f); Settings.Set("backdrop", "picture");
        });
      }, () => Settings.Str("wallpaper") == "" ? "›" : Path.GetFileName(Settings.Str("wallpaper"))));
      more(Flag("showNames"));
      r.Add(Choice("textSize", new[] { "auto", "100", "115", "130" }, by("textSize")));
      more(Flag("showStoreBadge"));
      more(Flag("snow"));
      more(Choice("edges", new[] { "0", "2", "4", "6" }, v => v == "0" ? L.T("night.off") : v + "%", true));
      more(Choice("night", new[] { "0", "15", "30", "45", "60" }, v => v == "0" ? L.T("night.off") : v + "%", true));
      more(Choice("nightFrom", new[] { "19", "20", "21", "22", "23", "0" }, v => v.PadLeft(2, '0') + ":00", true));
      more(Action_("set.themes", () => {
        string d = Paths.In("themes");
        Directory.CreateDirectory(d);
        string f = Path.Combine(d, "my-theme.json");
        if (!File.Exists(f))
          File.WriteAllText(f, "{\r\n  \"name\": \"My theme\",\r\n  \"background\": \"#101418\",\r\n  \"panel\": \"#1C232B\",\r\n  \"hover\": \"#313C49\",\r\n  \"text\": \"#F2F4F6\",\r\n  \"muted\": \"#9DA8B4\",\r\n  \"accent\": \"#7CC4FF\"\r\n}\r\n");
        Runner.Explore(d);
      }));
      more(Action_("themes.open", () => ThemeFile.AskOpen(Win)));
      more(Action_("themes.save", () => ThemeFile.AskSave(Win)));
      if (ThemeFile.Own) more(Action_("themes.remove", () => ThemeFile.Remove(Win)));
    }
    if (page == "speed") {
      var preset = new Entry {
        Text = L.T("set.preset"), Help = L.T("set.preset.help"), Value = () => L.T("preset." + Settings.Preset)
      };
      var ps = new[] { "full", "balanced", "low" };
      preset.Step = d => Settings.Preset = ps[(Math.Max(0, Array.IndexOf(ps, Settings.Preset)) + 3 + d) % 3];
      preset.Do = () => Win.Show(Popup.Menu(L.T("set.preset"), ps.Select(p => new Entry {
        Text = L.T("preset." + p), Check = () => Settings.Preset == p, Do = () => Settings.Preset = p
      })));
      r.Add(preset);
      r.Add(Flag("trailers"));
      more(Head("speed.each"));
      foreach (string k in Settings.EffectKeys) if (k != "trailers") more(Flag(k));
      if (Mains.Any) more(Flag("batterySave"));
      more(Head("speed.trailers"));
      more(Choice("trailerDelay", new[] { "2", "4", "7", "12" }, v => L.T("time.sec", v), true));
      more(Choice("trailerCacheMb", new[] { "128", "256", "512", "1024", "2048" }, v => L.T("size.mb", v), true));
      more(Action_("speed.clear", () => {
        Win.Back.Pause(true); Trailer.Clear(); Win.Toast(L.T("done"));
      }, () => L.T("size.mb", Trailer.Size() >> 20)));
    }
    if (page == "pad") {
      r.Add(new Entry { Icon = "live", Text = L.T("pad.test"), Help = L.T("pad.test.help"), Value = () => "", Do = () => { } });
      foreach (var p in Pads.List) {
        var i = p;
        r.Add(new Entry {
          Text = i.Name, Help = L.T("pad.kind." + i.Kind), Value = () => i.Battery < 0 ? "" : (i.Approx ? "≈ " : "") + i.Battery
          + "%", Do = () => { }
        });
        if (i.Kind == "generic" || i.Kind == "nintendo") {
          r.Add(Action_("pad.assign", () => Assign(i)));
          r.Add(Action_("pad.unassign", () => { Pads.SaveMap(i.Key, null); Win.Toast(L.T("done")); }));
          r.Add(new Entry { Text = L.T("xpad.title"), Help = L.T("xpad.short"), Value = () => "›", Do = () => XPad.Offer(Win, i) });
        }
      }
      if (Pads.List.Count == 0) r.Add(new Entry { Text = L.T("pad.none"), Help = L.T("pad.none.help"), Do = () => Fill() });
      r.Add(Choice("padGlyphs", new[] { "auto", "xbox", "ps", "nintendo" }, by("glyphs")));
      r.Add(Flag("padSwapOk"));
      r.Add(Flag("padRumble"));
      more(Flag("asXbox"));
      r.Add(new Entry { Text = L.T("asx.setup"), Help = AsXbox.Status, Value = () => "›", Do = () => AsXbox.Setup(Win) });
      more(Choice("padDeadzone", new[] { "20", "35", "50", "65" }, v => v + "%", true));
    }
    if (page == "sound") {
      r.Add(Flag("sounds"));
      r.Add(Choice("trailerVolume", new[] { "0", "10", "25", "50", "100" }, v => v == "0" ? L.T("night.off") : v + "%", true));
      more(Choice("musicVolume", new[] { "10", "25", "50", "100" }, v => v + "%", true));
      r.Add(Head("sound.outputs"));
      string now = Audio.Default();
      foreach (var o in Audio.All()) {
        var x = o;
        r.Add(new Entry { Text = x.Name, Value = () => string.Equals(x.Id, now, StringComparison.OrdinalIgnoreCase)
            ? L.T("sound.active") : L.T("sound.switch"), Do = () => {
          Audio.Use(x.Id); Win.SoundChanged(); Fill();
        } });
      }
      r.Add(Head("sound.battery"));
      foreach (var c in Battery.Bluetooth()) {
        var x = c; r.Add(new Entry { Text = x.Name, Value = () => x.Level + "%", Do = () => { } });
      }
      more(Action_("set.headsetTool", () => {
        Menus.OpenFile(Win, "HeadsetControl", "headsetcontrol*.exe", f => {
          Settings.Set("headsetTool", f);
          var l = Battery.FromTool();
          Win.Toast(l.Count > 0 ? l[0].Name + " " + l[0].Level + "%" : L.T("sound.toolnone"));
          Win.SoundChanged();
        });
      }, () => Settings.Str("headsetTool") == "" ? "›" : "✓"));
      more(Action_("sound.toolsite", () => Runner.Web("https://github.com/Sapd/HeadsetControl")));
    }
    if (page == "beta") {
      r.Add(Flag("knob"));
      (Settings.Bool("knob") ? new Action<Entry>(r.Add) : more)(Choice("knobButton", Knob.Buttons, v => L.T(v == "auto" ? "glyphs.auto" : "btn." + v)));
      r.Add(Flag("padWake"));
      r.Add(Flag("afterLoads"));
      r.Add(Flag("heroic"));
      r.Add(Flag("touch"));
      r.Add(Flag("voice"));
      r.Add(Head("store.emu"));
      r.Add(Action_("emu.add", () => EmuStore.Add(Win)));
      var emus = EmuStore.All;
      for (int k = 0; k < emus.Count; k++) {
        int me = k;
        r.Add(new Entry {
          Text = emus[k].Name, Help = emus[k].Folder, Value = () => "›", Do = () => EmuStore.Menu(Win, me)
        });
      }
      r.Add(Head("beta.youtube"));
      r.Add(Flag("youtube"));
      Action<Entry> tube = Settings.Bool("youtube") ? new Action<Entry>(r.Add) : more;
      tube(Choice("browser", new[] { "auto" }.Concat(Tube.Browsers().Select(b => b.Key)).ToList(), v => v == "auto"
          ? L.T("browser.auto") : v));
      tube(Flag("tubeCorner"));
      tube(Flag("tubeResume"));
      tube(Action_("tube.signin", () => { string bad = Tube.Open(Win, null, true); if (bad != null) Win.Toast(L.T(bad)); }));
      tube(Action_("tube.forget", () => Win.Show(Popup.Ask(L.T("tube.forget"), L.T("tube.forget.help"), L.T("remove"),
          () => Win.Toast(L.T(Tube.Forget() ? "done" : "tube.busy"))))));
    }
    if (page == "about") {
      r.Add(new Entry { Text = AppInfo.Name + " " + AppInfo.Version, Help = L.T("about.text"), Do = () => { } });
      r.Add(Action_("help.title", () => Win.Open(Help.Page(Win))));
      if (Updates.Can) {
        r.Add(Action_("update.page", () => Updates.Look(Win), () => Updates.Waiting == "" ? "›" : Updates.Waiting));
        more(Flag("updates"));
        more(Flag("updateSelf"));
      }
      r.Add(Action_("about.new", () => WhatsNew.Show(Win)));
      more(Flag("whatsNew"));
      more(Flag("guard"));
      r.Add(new Entry { Text = L.T("about.privacy"), Help = L.T("about.privacy.help"), Do = () => { } });
      r.Add(Action_("backup.save", () => Backup.AskSave(Win)));
      r.Add(Action_("backup.restore", () => Backup.AskRestore(Win)));
      more(Flag("backupWeekly"));
      more(Action_("backup.auto", () => Backup.Choose(Win), () => Backup.Copies.Count == 0 ? "›" : Backup.Copies.Count + "  ›"));
      more(Action_("about.data", () => Runner.Explore(Paths.Data)));
      r.Add(Action_("about.report", () => Report.Copy(Win)));
      more(Action_("about.wizard", () => { Settings.Set("firstRun", true); Win.Rebuild(); }));
      if (Installed.Can) {
        more(Flag("inWindows"));
        r.Add(Action_("remove.title", () => Remover.Offer(Win)));
      }
    }
    return r;
  }

  // ---------- controller ----------
  public void PadLive(PadState s) {
    if (live == null) return;
    string t = string.Join("  ", Enum.GetValues(typeof(Btn)).Cast<Btn>().Where(b => b != Btn.None && (s.B & b) != 0)
        .Select(b => L.T("btn." + b)));
    if (Math.Abs(s.LX) > .3 || Math.Abs(s.LY) > .3) t += "  L " + (int)(s.LX * 100) + ":" + (int)(s.LY * 100);
    if (Math.Abs(s.RX) > .3 || Math.Abs(s.RY) > .3) t += "  R " + (int)(s.RX * 100) + ":" + (int)(s.RY * 100);
    if (live.Text != t) live.Text = t;
  }
  void Assign(PadInfo p) {
    var map = new Dictionary<Btn, int>(); int k = 0; Action next = null; next = () => {
      if (k >= Pads.Assignable.Length) {
        if (map.Count > 0) Pads.SaveMap(p.Key, map); Win.ClosePop(); Win.Toast(L.T("pad.saved")); return;
      }
      var b = Pads.Assignable[k];
      int step = k;
      var pop = Popup.Menu(L.T("pad.press", L.T("btn." + b)), new[] {
        new Entry { Text = L.T("pad.skip"), Value = () => (step + 1) + " / " + Pads.Assignable.Length, Stay = true,
        Do = () => { k++; next(); } }
      });
      var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
      pop.RawWait = (key, raw) => {
        if (key != p.Key || Win.Pop != pop) return;
        t.Stop();
        int n = 0;
        while ((raw >> n & 1) == 0) n++;
        foreach (var had in map.Where(x => x.Value == n).Select(x => x.Key).ToList()) map.Remove(had);
        map[b] = n;
        k++;
        next();
      };
      t.Tick += (o, e) => { t.Stop(); if (Win.Pop == pop && k == step) { k++; next(); } };
      t.Start();
      Win.Show(pop);
    };
    next();
  }
}

static class Autostart {
  const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
  // The launcher was moved to another folder: Windows is told about the new place
  public static void Refresh() {
    try {
      using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key)) {
        string v = k == null ? null : k.GetValue(AppInfo.Name) as string;
        if (v == null || v.StartsWith("\"" + Paths.Exe + "\"", StringComparison.OrdinalIgnoreCase)) return;
      }
      On = true;
    } catch (Exception e) { Log.Error("autostart", e); }
  }
  public static bool On {
    get {
      try {
        using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key)) return k != null && k.GetValue(AppInfo.Name) != null;
      } catch { return false; }
    }
    set {
      if (Test.NoDialogs) return;
      try {
        using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key))
          if (value) k.SetValue(AppInfo.Name, "\"" + Paths.Exe + "\" " + Paths.Extra + "--minimized");
        else k.DeleteValue(AppInfo.Name, false);
      } catch (Exception e) { Log.Error("autostart", e); }
    }
  }
}
}
