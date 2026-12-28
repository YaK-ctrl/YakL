// What the popup menus contain, and dialogs for choosing files and folders.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace YakL {

static class Menus {
  public static void Quick(Win w) {
    var l = new List<Entry>();
    if (Runner.Now != null) {
      var g = Runner.Now; l.Add(new Entry { Icon = "\uE8A7", Text = L.T("quick.game", g.Title), Do = () => w.Play(g) });
    }
    l.Add(new Entry { Icon = "\uE767", Text = L.T("quick.volume"), Value = () => {
      int v = Audio.Level; return v < 0 ? "" : "◂  " + (Audio.Muted ? 0 : v) + "%  ▸";
    }, Step = d => Audio.Step(d), Stay = true, Do = () => { } });
    l.Add(new Entry { Icon = "\uE7F5", Text = L.T("quick.sound"), Do = () => Sound(w) });
    if (Away.Any)
      l.Add(new Entry { Icon = "\uE896", Text = L.T("loads.title"), Do = () => w.Open(Loads.Page(w)) });
    if (Settings.Bool("wishes"))
      l.Add(new Entry { Icon = "\uE734", Text = L.T("wish.title"), Do = () => w.Open(Wishes.Page(w)) });
    if (Releases.On) l.Add(new Entry { Icon = "\uE787", Text = L.T("cal.title"), Do = () => w.Open(Releases.Page(w)) });
    if (Settings.Bool("gifts")) l.Add(new Entry { Icon = "\uF133", Text = L.T("gifts.title"), Do = () => w.Open(Gifts.Page(w)) });
    l.Add(new Entry { Icon = "\uE8B1", Text = L.T("quick.random"), Do = () => {
      var all = Library.Games(); if (all.Count > 0) w.OpenGame(all[new Random().Next(all.Count)]);
    } });
    l.Add(new Entry { Icon = "\uE72C", Text = L.T("quick.scan"), Do = () => w.Rescan(true) });
    l.Add(new Entry { Icon = "\uE713", Text = L.T("settings"), Do = () => {
      if (!(w.TopScreen is Setup)) w.Push(new Setup(w, 0, 0));
    } });
    l.Add(new Entry { Icon = "\uE708", Text = L.T("set.dnd"), Check = () => Settings.Bool("dnd"), Stay = true,
        Do = () => Settings.Set("dnd", !Settings.Bool("dnd")) });
    if (Settings.Bool("helpMenu")) l.Add(new Entry { Icon = "\uE897", Text = L.T("help.title"), Do = () => w.Open(Help.Page(w)) });
    if (Carry.Can) l.Add(new Entry { Icon = "\uE7F4", Text = L.T("carry.next"), Do = () => Carry.Next(w) });
    l.Add(new Entry {
      Icon = "\uE921", Text = L.T("quick.hide"), Do = () => w.WindowState = System.Windows.WindowState.Minimized
    });
    l.Add(new Entry { Icon = "\uE7E8", Text = L.T("quick.exit"), Do = () => Exit(w) });
    w.Show(Popup.Menu(L.T("quick.title"), l));
  }
  public static void Exit(Win w) {
    w.Show(Popup.Menu(L.T("power.title"), new[] {
      new Entry { Icon = "\uE711", Text = L.T("power.close", AppInfo.Name), Do = () => { if (!Test.NoDialogs) w.Close(); } },
      new Entry { Icon = "\uE708", Text = L.T("power.sleep"), Do = () => Power.Do("sleep") },
      new Entry { Icon = "\uE777", Text = L.T("power.restart"), Do = () => Sure(w, "restart") },
      new Entry { Icon = "\uE7E8", Text = L.T("power.off"), Do = () => Sure(w, "off") }
    }));
  }
  static void Sure(Win w, string what) {
    string text = Runner.Now != null ? L.T("power.game", Runner.Now.Title) : L.T("power.ask");
    w.Show(Popup.Ask(L.T("power." + what), text, L.T("power." + what), () => Power.Do(what)));
  }
  public static void Sound(Win w) {
    var all = Audio.All(); if (all.Count == 0) { w.Toast(L.T("sound.none")); return; } string now = Audio.Default();
    w.Show(Popup.Menu(L.T("quick.sound"), all.Select(o => new Entry { Icon = o.Icon, Text = o.Name,
        Check = () => string.Equals(o.Id, now, StringComparison.OrdinalIgnoreCase), Do = () => {
      w.Toast(Audio.Use(o.Id) ? L.T("sound.now", o.Name) : L.T("sound.fail")); w.SoundChanged();
    } })));
  }
  public static void ForGame(Win w, Game g) {
    bool demo = g.Store == "demo";
    var l = new List<Entry> {
      new Entry { Icon = "\uE768", Text = L.T(g.IsApp ? "hint.start" : "game.play"), Do = () => w.Play(g) }
    };
    if (!g.IsApp && !(w.TopScreen is GamePage))
      l.Add(new Entry { Icon = "\uE946", Text = L.T("game.page"), Do = () => w.OpenGame(g) });
    if (!g.IsApp)
      l.Add(new Entry {
        Icon = g.Fav ? "\uE735" : "\uE734", Text = L.T(g.Fav ? "game.unfav" : "game.fav"),
        Do = () => { g.Fav = !g.Fav; Library.Keep(g); }
      });
    l.AddRange(new[] { Twins.Row(w, g), Thief.Row(w, g) }.Where(x => x != null));
    if (!g.IsApp) l.Add(new Entry { Icon = "\uE8EC", Text = L.T("tags.title"), Do = () => TagMenu(w, g) });
    if (!demo)
      l.Add(new Entry { Icon = "\uE8AC", Text = L.T("game.rename"), Do = () => w.Show(Popup.Input(L.T("game.rename"), g.Title,
          s => {
        g.OwnName = s == g.Name ? "" : s; Library.Keep(g); if (!g.IsApp && g.Store != "steam") w.FetchArt(new[] { g });
      })) });
    if (g.Own || !demo && !g.IsApp)
      l.Add(new Entry { Icon = "\uE756", Text = L.T("game.start"), Do = () => StartMenu(w, g) });
    if (!demo && !g.IsApp) {
      l.Add(new Entry { Icon = "\uE8B9", Text = L.T("game.art"), Do = () => ArtMenu(w, g) });
      if (Directory.Exists(g.Dir))
        l.Add(new Entry { Icon = "\uE8B7", Text = L.T("game.folder"), Do = () => Runner.OpenFolder(g) });
      l.Add(new Entry { Icon = "\uE722", Text = L.T("shots.title"), Do = () => Shots.Open(w, g) });
      if (Settings.Bool("music") || Settings.Bool("musicFind"))
        l.Add(new Entry { Icon = "\uE8D6", Text = L.T("game.music"), Do = () => Music.Menu(w, g) });
      if (Settings.Bool("saves"))
        l.Add(new Entry { Icon = "\uE74E", Text = L.T("saves.title"), Do = () => w.Open(Saves.Page(w, g)) });
      if (g.Store == "steam")
        l.Add(new Entry {
          Icon = "\uE74D", Text = L.T("game.uninstall"), Do = () => Runner.Store("steam://uninstall/" + g.SteamId)
        });
      string id = g.AppId;
      if (id != "")
        l.Add(new Entry {
          Icon = "\uE774", Text = L.T("game.steam"), Do = () => Runner.Web("https://store.steampowered.com/app/" + id)
        });
    }
    if (g.Store == "manual")
      l.Add(new Entry { Icon = "\uE74D", Text = L.T("game.remove"), Do = () => {
        Library.RemoveManual(g); w.Toast(L.T("game.removed", g.Title), L.T("undo"), () => Library.PutBack(g));
      } });
    if (!demo)
      l.Add(new Entry { Icon = "\uE8DE", Text = L.T(g.IsApp ? "game.togames" : "game.toapps"), Do = () => {
        string was = g.Kind;
        g.Kind = g.IsApp ? "game" : "app";
        Library.Keep(g);
        w.Toast(L.T("game.moved", g.Title), L.T("undo"), () => { g.Kind = was; Library.Keep(g); });
      } });
    if (g.Store != "manual") l.Add(new Entry { Icon = "\uED1A", Text = L.T("game.hide"), Do = () => {
      // With all its copies, otherwise the next one would take its place
      var all = (g.Copies ?? new List<Game> { g }).ToList();
      Action<bool> hide = on => { foreach (var x in all) { x.Hidden = on; Library.Keep(x, x == all[all.Count - 1]); } };
      hide(true);
      w.Toast(L.T("game.hidden", g.Title), L.T("undo"), () => hide(false));
    } });
    w.Show(Popup.Menu(g.Title, l));
  }
  static void TagMenu(Win w, Game g) {
    var l = Library.Tags.Select(x => new Entry {
      Text = x, Stay = true, Check = () => Library.Tagged(g, x), Do = () => Library.Tag(g, x, !Library.Tagged(g, x))
    }).ToList();
    l.Add(new Entry { Icon = "\uE710", Text = L.T("tags.new"), Do = () => w.Show(Popup.Input(L.T("tags.name"), "", s => {
      s = s.Trim();
      if (s == "") return;
      Library.Tag(g, s.Length > 40 ? s.Substring(0, 40) : s, true);
      w.Toast(L.T("tags.added", g.Title, s));
    })) });
    w.Show(Popup.Menu(L.T("tags.title"), l));
  }
  // The launcher guesses which file starts a game from a folder. Here the guess can be corrected
  static void StartMenu(Win w, Game g) {
    var l = new List<Entry>();
    if (g.Own) {
      l.Add(new Entry { Text = L.T("start.file"), Value = () => Path.GetFileName(g.Program), Do = () => {
        OpenFile(w, L.T("start.file"), "*.exe;*.bat;*.cmd", f => {
          g.OwnExe = f == g.Exe ? "" : f; Library.Keep(g); w.Toast(L.T("done"));
        }, Path.GetDirectoryName(g.Program));
      } });
      l.Add(new Entry { Text = L.T("start.args"), Value = () => g.OwnArgs, Do = () => w.Show(Popup.Input(L.T("start.args.ask"),
          g.OwnArgs, s => { g.OwnArgs = s; Library.Keep(g); w.Toast(L.T("done")); })) });
    }
    if (!g.IsApp) {
      l.Add(new Entry { Text = L.T("start.sound"), Value = () => Together.SoundName(g), Do = () => Together.SoundMenu(w, g) });
      l.Add(new Entry { Text = L.T(g.With == "" ? "start.with" : "start.with.stop"),
          Value = () => Path.GetFileNameWithoutExtension(g.With), Do = () => Together.WithMenu(w, g) });
    }
    l.AddRange(new[] { AsXbox.Row(w, g), NoAsk.Row(w, g) }.Where(x => x != null));
    bool link = Links.Has(g);
    l.Add(new Entry { Text = L.T(link ? "start.link.off" : "start.link"), Do = () =>
        w.Toast(L.T(!Links.Set(g, !link) ? "start.link.no" : link ? "done" : "start.link.on")) });
    if (g.OwnExe != "" || g.OwnArgs != "")
      l.Add(new Entry { Text = L.T("start.reset"), Do = () => {
        g.OwnExe = g.OwnArgs = ""; Library.Keep(g); w.Toast(L.T("done"));
      } });
    w.Show(Popup.Menu(L.T("game.start"), l));
  }
  // kind: "cover" or "hero", the background
  public static bool SetArt(Win w, Game g, string kind, string file) {
    try {
      byte[] b = File.ReadAllBytes(file);
      if (!Pictures.Good(b)) { w.Toast(L.T("pick.bad")); return false; }
      string dir = Path.Combine(Paths.Art, Paths.Safe(g.Id));
      Directory.CreateDirectory(dir);
      foreach (string e in new[] { ".png", ".jpg" }) File.Delete(Path.Combine(dir, kind + e));
      File.WriteAllBytes(Path.Combine(dir, kind + (b[0] == 0x89 ? ".png" : ".jpg")), b);
      Library.Keep(g);
      w.Back.Refresh();      // the background and the colour are taken again at once
      return true;
    } catch (Exception e) { Log.Error("own art", e); w.Toast(L.T("pick.bad")); return false; }
  }
  static void ArtMenu(Win w, Game g) {
    Action<string> own = kind => OpenFile(w, L.T("pick.picture"), "*.jpg;*.jpeg;*.png", f => SetArt(w, g, kind, f));
    w.Show(Popup.Menu(L.T("game.art"), new[] { new Entry { Text = L.T("art.cover"), Do = () => own("cover") },
        new Entry { Text = L.T("art.hero"), Do = () => own("hero") },
        new Entry { Text = L.T("art.steamid"), Value = () => g.AppId, Do = () => w.Show(Popup.Input(L.T("art.steamid.ask"),
        g.AppId, s => {
      var m = System.Text.RegularExpressions.Regex.Match(s, @"(?:app/)?(\d{1,9})");
      g.OwnSteamId = s == "" ? "0" : m.Success ? m.Groups[1].Value : g.OwnSteamId;
      Library.Keep(g);
      w.FetchArt(new[] { g });
    })) }, new Entry { Text = L.T("art.reset"), Do = () => {
      try {
        string d = Path.Combine(Paths.Art, Paths.Safe(g.Id)); if (Directory.Exists(d)) Directory.Delete(d, true);
      } catch (Exception e) { Log.Error("art reset", e); }
      g.OwnSteamId = "";
      Library.Keep(g);
      w.Back.Refresh();
      w.FetchArt(new[] { g });
    } } }));
  }
  // With a controller the launcher shows its own list, with a mouse the usual window of Windows
  public static void OpenFile(Win w, string title, string mask, Action<string> done, string dir = null) {
    if (w.PadMode) { w.Push(Picker.Page(w, title, dir ?? "", mask, done)); return; }
    if (Test.NoDialogs) return;
    var d = new Microsoft.Win32.OpenFileDialog {
      Title = title, Filter = title + "|" + mask, CheckFileExists = true, DereferenceLinks = false, InitialDirectory = dir ?? ""
    };
    if (d.ShowDialog(w) == true) done(d.FileName);
  }
  public static void PickFile(Win w, bool app) {
    OpenFile(w, L.T(app ? "apps.add" : "add.title"), "*.exe;*.lnk;*.url;*.bat;*.cmd", f => w.AddFile(f, app));
  }
  public static void AskFolder(Win w, string text, Action<string> done) {
    if (w.PadMode) { w.Push(Picker.Page(w, text, "", null, done)); return; }
    if (Test.NoDialogs) return;
    using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = text, ShowNewFolderButton = false })
      if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) done(d.SelectedPath);
  }
  public static void PickFolder(Win w) { AskFolder(w, L.T("folders.ask"), p => AddFolder(w, p)); }
  public static void AddFolder(Win w, string p) {
    string bad = Folders.Wrong(p);
    if (bad != null) { w.Toast(L.T(bad)); return; }
    p = Known.Full(p);
    var l = Settings.List("folders");
    if (l.Any(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase))) { w.Toast(L.T("folder.have")); return; }
    l.Add(p);
    Settings.Set("folders", l.ToArray());
    w.Toast(L.T("folder.added", p));
  }
}
}
