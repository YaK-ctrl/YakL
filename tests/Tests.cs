// Tests without any test framework: build.ps1 -Test
// Stores are checked on invented files and an invented registry, so no store has to be installed.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YakL {

static class Tests {
  static int good, bad; static string box;
  static void Ok(string what, bool yes) { if (yes) good++; else { bad++; Console.WriteLine("FAIL  " + what); } }
  static void Same(string what, object got, object want) {
    Ok(what + ": got \"" + got + "\", expected \"" + want + "\"", Equals(got, want));
  }
  // --only pages, --but pages: two halves for two processes at the same time
  static string only, but;
  static void Part(string name, Action a) {
    if (only != null && !name.Contains(only) || but != null && name.Contains(but)) return;
    var clock = System.Diagnostics.Stopwatch.StartNew();
    int was = bad;
    try { a(); } catch (Exception e) { bad++; Console.WriteLine("FAIL  " + name + ": " + e); }
    Console.WriteLine((bad == was ? "ok    " : "      ") + name + (clock.ElapsedMilliseconds < 1000 ? "" : ", " + clock.ElapsedMilliseconds / 1000 + " s"));
  }
  static string In(params string[] p) { return Path.Combine(new[] { box }.Concat(p).ToArray()); }
  static string Put(string f, string text) {
    f = In(f); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, text, new UTF8Encoding(false)); return f;
  }
  static string Exe(string f, int kb = 200) {
    f = In(f);
    Directory.CreateDirectory(Path.GetDirectoryName(f));
    File.WriteAllBytes(f, new byte[kb * 1024]);
    var old = DateTime.Now.AddDays(-3);
    File.SetCreationTime(f, old);
    File.SetLastWriteTime(f, old);
    return f;
  }
  static Dictionary<string, string> D(params string[] a) {
    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (int k = 0; k < a.Length; k += 2) d[a[k]] = a[k + 1];
    return d;
  }
  static string Esc(string p) { return p.Replace("\\", "\\\\"); }

  // Tests.exe --culture tr-TR: as on a Windows with other letters, numbers and calendar
  [STAThread] static int Main(string[] a) {
    int o = Array.IndexOf(a, "--only"), b = Array.IndexOf(a, "--but");
    if (o >= 0) only = a[o + 1];
    if (b >= 0) but = a[b + 1];
    int at = Array.IndexOf(a, "--culture");
    if (at >= 0) {
      var c = System.Globalization.CultureInfo.GetCultureInfo(a[at + 1]);
      System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = c;
      System.Threading.Thread.CurrentThread.CurrentCulture = System.Threading.Thread.CurrentThread.CurrentUICulture = c;
    }
    box = Path.Combine(Path.GetTempPath(), "yakl-tests-" + Guid.NewGuid().ToString("N").Substring(0, 8));
    Directory.CreateDirectory(box);
    // Several runs at the same time must not see the temporary files of each other
    Directory.CreateDirectory(In("tmp"));
    foreach (string v in new[] { "TMP", "TEMP" }) Environment.SetEnvironmentVariable(v, In("tmp"));
    Paths.Data = In("data");
    Net.Off = true;
    Ui.Still = true;
    Known.ProgramData = In("ProgramData");
    Known.AppData = In("AppData");
    Known.Local = In("LocalData");
    Shots.Videos = In("Videos");
    Shots.Photos = In("Photos");
    Shots.Docs = In("Docs");
    Links.Desktop = In("Desk ★ top");
    Links.Menu = In("Start");
    Known.Drives = new List<string> { In("DriveX") };
    Reg.Fake = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    L.Use("en");
    try {
      Part("texts", Texts);
      Part("settings", SettingsWork);
      Part("steam", Steam);
      Part("epic", Epic);
      Part("gog, ubisoft, ea, rockstar", RegistryStores);
      Part("xbox", Xbox);
      Part("battle.net, amazon", UninstallStores);
      Part("riot, itch", RiotItch);
    Part("databases of stores", Databases);
    Part("own screenshots", OwnShots);
    Part("battle.net, its own file", ProductDb);
    Part("ea, rockstar, epic: other records", OtherRecords);
      Part("folders", FolderGames);
      Part("library", LibraryWork);
      Part("controllers", Controllers);
      Part("menu actions", Actions);
      Part("trailers", Trailers);
      Part("steam pages", Pages);
      Part("pictures from other stores", StorePictures);
      Part("search", Search);
      Part("answers on the disk", () => {
        string f = In(@"data\cache\web\one.json");
        Same("nothing yet", Net.Cached("https://x.y/", "one.json", 1), null);
        Ok("kept", Net.Keep(f, Encoding.UTF8.GetBytes("ответ")) && Net.Keep(f, Encoding.UTF8.GetBytes("ответ 2")));
        Same("read", Net.Cached("https://x.y/", "one.json", 1), "ответ 2");
        Same("nothing else is left", Directory.GetFiles(Path.GetDirectoryName(f), "one*").Length, 1);
        using (File.Open(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
          Same("busy", Net.Cached("https://x.y/", "one.json", 1), null);
          Ok("busy: no error outside", !Net.Keep(f, new byte[3]));
        }
        Same("still whole", Net.Cached("https://x.y/", "one.json", 1), "ответ 2");
        Same("nothing else is left again", Directory.GetFiles(Path.GetDirectoryName(f), "one*").Length, 1);
      });
      Part("a Steam game during an update", () => {
        Func<int, int, int, int, bool> whole = (f, when, size, build) => SteamStore.Whole(J.Get(Vdf.Parse("\"AppState\" { \"StateFlags\" \"" + f
            + "\" \"LastUpdated\" \"" + when + "\" \"SizeOnDisk\" \"" + size + "\" \"buildid\" \"" + build + "\" }"), "AppState"));
        Ok("installed", whole(4, 1, 1, 1) && whole(4, 0, 0, 0) && whole(6, 1, 1, 1));
        Ok("an update", whole(1026, 1796004857, 1000, 77) && whole(2, 1796004857, 1000, 77));
        Ok("the first download", !whole(1026, 0, 0, 0) && !whole(1026, 0, 0, 77) && !whole(1026, 1796004857, 0, 77));
        Ok("uninstalled", !whole(1, 1796004857, 1000, 77) && !whole(0, 1796004857, 1000, 77));
      });
      Part("place of the window", () => {
        Rect small = new Rect(0, 0, 1093, 574), wide = new Rect(0, 0, 2560, 1400), two = new Rect(-1920, 0, 4480, 1440);
        Ok("a small laptop", small.Contains(Win.Room("", small, small)));
        Same("usual", Win.Room(null, wide, wide), new Rect(640, 340, 1280, 720));
        Same("as it was left", Win.Room("-1800,100,900,600", wide, two), new Rect(-1800, 100, 900, 600));
        Same("that monitor is gone", Win.Room("-1800,100,900,600", wide, wide), new Rect(640, 340, 1280, 720));
        foreach (string s in new[] { "a,b,c,d", "1,2,3", "0,0,10,10", "NaN,0,900,600", "0,0,90000,600", "0,Infinity,900,600" })
          Same("damaged: " + s, Win.Room(s, wide, wide), new Rect(640, 340, 1280, 720));
      });
      Put(@"Portable\file.txt", "");
      Ok("a folder for settings", Paths.Writable(In(@"Portable\data")) && Directory.GetFiles(In(@"Portable\data")).Length == 0);
      Ok("no place for settings", !Paths.Writable(In(@"Portable\file.txt\data")));
      Part("one press, two sources", TwoSources);
      Part("a finger", () => {
        var f = new Swipe();
        bool side = false;
        Func<double, double, int> go = (x, y) => f.Move(new Point(x, y), 100, 50, out side);
        Ok("nothing is pressed", go(500, 500) == 0 && !f.Up());
        f.Down(new Point(300, 300));
        Ok("a shaky hand is a tap", go(320, 330) == 0 && !f.Pulled && !f.Up());
        f.Down(new Point(300, 300));
        Ok("up", go(305, 255) == -1 && !side && f.Pulled);
        Ok("further", go(305, 250) == 0 && go(305, 160) == -2);
        Ok("and back", go(305, 255) == 2 && go(305, 300) == 1 && go(305, 345) == 1);
        Ok("it does not turn aside", go(900, 345) == 0 && !side);
        Ok("not a press", f.Up() && !f.Up() && go(305, 100) == 0);
        f.Down(new Point(300, 300));
        Ok("sideways", go(255, 290) == -1 && side && go(155, 290) == -1);
        f.Down(new Point(300, 300));
        Ok("this page does not move so, but it is no tap", f.Move(new Point(100, 300), 0, 50, out side) == 0 && f.Up());
      });
      Ok("a temporary copy", Paths.Fleeting(Path.Combine(Path.GetTempPath(), @"Temp1_x.zip\YakL.exe")));
    Ok("a usual copy", !Paths.Fleeting(@"C:\Users\Ann\Documents\YakL.exe"));
    foreach (string tool in new[] {
      "UnityCrashHandler64.exe", "CrashReportClient.exe", "crashpad_handler.exe", "CrashSender1403.exe", "CrashReporter.exe",
      "unins000.exe", "setup.exe", "vc_redist.x64.exe", "QtWebView2.exe", "cefprocess.exe", "steamwebhelper.exe", "UE4CrashReport.exe",
      "CrashUploader.Publish.exe", "crash.exe", "CefSharp.BrowserSubprocess.exe", "BsSndRpt64.exe"
    }) Ok("not a game: " + tool, Folders.Tool.IsMatch(tool));
    foreach (string game in new[] {
      "CrashBandicoot4.exe", "CrashBandicootNSaneTrilogy.exe", "Crashlands.exe", "Crashday.exe", "SpaceflightSimulator.exe",
      "Spacefarer.exe", "Icefall.exe", "CrashDrive3.exe", "Peaceful.exe", "ForceField.exe"
    }) Ok("a game: " + game, !Folders.Tool.IsMatch(game));
    var tr = System.Threading.Thread.CurrentThread.CurrentCulture;
    System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
    Ok("Turkish: big and small letters", Folders.Tool.IsMatch("UNINS000.EXE") && !Folders.Tool.IsMatch("ICEFALL.EXE")
        && Runner.GoodUri("ITCH://x/1") && Runner.GoodUri("LINK2EA://x"));
    System.Threading.Thread.CurrentThread.CurrentCulture = tr;
    Same("discs", string.Join("|", new[] { "Quest (USA) (Disc 1).cue", "Quest (USA) (Disc 2).cue", "Quest (CD 03) [!].cue", "Quest (Disc 10).chd" }
        .Select(EmuStore.Title)), "Quest|Quest (Disc 2)|Quest (CD 3)|Quest (Disc 10)");
    Ok("usual connections", !Metered.Paid(0) && !Metered.Paid(1) && !Metered.Paid(0x20001));
    Ok("paid connections", Metered.Paid(2) && Metered.Paid(4) && Metered.Paid(0x40001) && Metered.Paid(0x10001));
    // The bug report tells nothing about the person
    string who = Environment.UserName;
    Same("a clean line", Report.Clean("no access to \"C:\\Users\\" + who + "\\My games\\x.txt\" for " + who + ", \\\\nas\\share\\a b"),
        "no access to \"<path>\" for <name>, <path>");
    var errs = Report.Errors(new[] { "2026-01-01 10:00:00 ERROR a: X: one", "2026-01-01 10:00:01 scan: 3", "2026-01-01 10:00:02 ERROR b: X: two",
        "2026-01-01 10:00:03 ERROR a: X: one", "", "   at Somewhere ERROR " }, 15);
    Same("newest errors, each one once", string.Join("|", errs), "2026-01-01 10:00:02 ERROR b: X: two|2026-01-01 10:00:03 ERROR a: X: one");
    string rep = Report.Make();
    Ok("the report has all parts", new[] { AppInfo.Version, "Windows: ", "PC: ", "Screens: ", "Controllers: ", "Last errors: " }.All(rep.Contains));
    Ok("no paths and names in the report", !Regex.IsMatch(rep, @"[A-Za-z]:\\") && rep.IndexOf(who, StringComparison.OrdinalIgnoreCase) < 0);
    var abc = "0-9 0-9 A A A B C C".Split(' ').ToList();
    Same("letters forward", string.Join(" ", new[] { 0, 1, 2, 4, 5, 6, 7 }.Select(x => GameGrid.Jump(abc, x, 1))), "2 2 5 5 6 7 7");
    Same("letters back", string.Join(" ", new[] { 0, 1, 2, 4, 5, 6, 7 }.Select(x => GameGrid.Jump(abc, x, -1))), "0 0 0 2 2 5 6");
    Same("first letters", string.Join(" ", new[] { "\"Quoted\"", "7 Days", "élan", "Ёж", "...", "", "原神", "ペルソナ", "검은사막", "Ệ" }.Select(GameGrid.Letter)),
        "Q 0-9 E Е # # 文 文 文 E");
    Same("swapped buttons over YouTube", string.Join("|", new[] { Btn.South, Btn.East | Btn.LB, Btn.South | Btn.East, Btn.Up }.Select(x => Tube.Swap(x))),
        string.Join("|", new[] { Btn.East, Btn.South | Btn.LB, Btn.South | Btn.East, Btn.Up }));
    // Two people with Steam on one PC
    string st = Path.GetDirectoryName(Exe(@"Two people\UserGameStats_100_70.bin"));
    Exe(@"Two people\UserGameStats_200_70.bin");
    Exe(@"Two people\UserGameStats_200_707.bin");
    File.SetLastWriteTimeUtc(Path.Combine(st, "UserGameStats_100_70.bin"), new DateTime(2025, 1, 1));
    File.SetLastWriteTimeUtc(Path.Combine(st, "UserGameStats_200_70.bin"), new DateTime(2026, 1, 1));
    Same("achievements of the one signed in", Path.GetFileName(Feats.Mine(st, "70", "76561197960265828")), "UserGameStats_100_70.bin");
    Same("nobody is signed in: the newest", Path.GetFileName(Feats.Mine(st, "70", "")), "UserGameStats_200_70.bin");
    Same("someone else: the newest", Path.GetFileName(Feats.Mine(st, "70", "76561197960265999")), "UserGameStats_200_70.bin");
    Ok("no file", Feats.Mine(st, "71", "") == null);
    Same("a whole disk", string.Join("|", new[] { "D:\\", "d:/", "D:\\Games\\", "\\\\pc\\share\\", "" }.Select(Known.Full)),
        "D:\\|d:\\|D:\\Games|\\\\pc\\share|");
    // A folder that is a link to another place
    string there = Path.GetDirectoryName(Exe(@"Moved\Real game\game.exe")), link = In("Moved link");
    using (var mk = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + there + "\"") {
        UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) mk.WaitForExit(5000);
    Ok("a link to a folder", Directory.Exists(link));
    Ok("its real place", string.Equals(Folders.Real(link), Folders.Real(there), StringComparison.OrdinalIgnoreCase)
        && !Folders.Real(link).EndsWith("link"));
    Same("no such folder", Folders.Real(@"Q:\none\at all"), @"Q:\none\at all");
    Directory.Delete(link);
    Ok("the link is gone, the files are not", File.Exists(Path.Combine(there, "game.exe")));
    // Names that look like service programs
    foreach (string one in new[] { "Crash Bandicoot 4", "Server Simulator", "Python Quest", "Crashlands" }) {
      string file = one.Replace(" ", "") + ".exe";
      Exe(@"Odd names\" + one + @"\" + file);
      Exe(@"Odd names\" + one + @"\UnityCrashHandler64.exe");
      Exe(@"Odd names\" + one + @"\unins000.exe");
      Same("game in " + one, Path.GetFileName(Folders.GuessExe(In(@"Odd names\" + one)) ?? ""), file);
    }
    Exe(@"Odd names\Setup\setup.exe");
    Ok("a folder with a setup only", Folders.GuessExe(In(@"Odd names\Setup")) == null);
    Same("a night of sleep is not play time", Runner.Awake(8 * 3600) + Runner.Awake(3.5) + Runner.Awake(-1), 6.5);
      Part("order of names", () => {
        var l = new[] { "Part 10", "part 2", "Part 1", "Part", "2048", "Part 2b", "Апрель", "Zoo 123456789012" }.Select(x => new Game { Name = x });
        Same("numbers", string.Join("|", Library.Sort(l, "name").Select(g => g.Title).Where(x => x.StartsWith("P", StringComparison.OrdinalIgnoreCase))),
            "Part|Part 1|part 2|Part 2b|Part 10");
      });
      Part("safe mode", () => {
        string mark = Paths.In("starting.txt");
        File.Delete(mark);
        Ok("two failed starts, the third is safe", !Safe.Begin() && !Safe.Begin() && Safe.Begin() && Safe.Begin());
        Safe.End();
        Ok("after a good one all is as usual", !File.Exists(mark) && !Safe.Begin());
        File.WriteAllText(mark, "abc");
        Ok("a damaged mark", !Safe.Begin() && File.ReadAllText(mark) == "1");
        Safe.End();
        Settings.Set("trailers", true);
        Settings.Set("theme", "paper");
        Settings.Safe = true;
        Ok("effects are off", !Settings.Bool("trailers") && Settings.Str("theme") == "graphite" && Settings.Preset == "low");
        Ok("the rest works", Settings.Bool("online") && Settings.Bool("showHints"));
        Settings.Safe = false;
        Ok("nothing was forgotten", Settings.Bool("trailers") && Settings.Str("theme") == "paper");
        Settings.Set("theme", "graphite");
      });
      Part("shortcuts", () => {
        string to = Exe(@"Игры ★\The Game.exe"), lnk = In(@"Links\one.lnk"), target, args, work;
        Shortcut.Write(lnk, to, "-windowed \"a b\"");
        Shortcut.Read(lnk, out target, out args, out work);
        Same("letters of every language", target + "|" + args + "|" + work, to + "|-windowed \"a b\"|" + Path.GetDirectoryName(to));
        Same("the program behind a shortcut", Together.Real(lnk) + "|" + Together.Real(to), to + "|" + to);
        File.Delete(to);
        Shortcut.Read(lnk, out target, out args, out work);
        Same("the program is gone", target, "");
        Shortcut.Read(Put(@"Links\bad.lnk", "not a shortcut"), out target, out args, out work);
        Same("a broken shortcut", target + args + work, "");
        foreach (string d in new[] { Links.Desktop, Links.Menu }) {
          Ok("no shortcut yet", !Links.Has(d));
          Links.Set(d, true);
          Ok("made", Links.Has(d) && Shortcut.Target(Path.Combine(d, AppInfo.Name + ".lnk")).Equals(Paths.Exe, StringComparison.OrdinalIgnoreCase));
          Links.Set(d, false);
          Ok("taken away", !Links.Has(d) && Directory.GetFiles(d).Length == 0);
        }
        // The launcher was moved
        string mine = Path.Combine(Links.Desktop, AppInfo.Name + ".lnk"), old = Exe(@"Old place\" + Path.GetFileName(Paths.Exe));
        Shortcut.Write(mine, old, "");
        Links.Refresh();
        Same("both copies are there: nothing changes", Shortcut.Target(mine), old);
        File.Delete(old);
        Links.Refresh();
        Same("corrected", Shortcut.Target(mine).ToLowerInvariant(), Paths.Exe.ToLowerInvariant());
        Links.Set(Links.Desktop, false);
        // Someone else's shortcut with the same name stays as it is
        string other = Exe(@"Other\other.exe");
        Shortcut.Write(mine, other, "");
        Links.Set(Links.Desktop, true);
        Links.Set(Links.Desktop, false);
        Same("not ours", Shortcut.Target(mine), other);
        File.Delete(mine);
      });
      Part("shortcut of one game", GameLink);
      Part("battery of the PC", () => {
        bool plug;
        Mains.Fake = new byte[] { 1, 128, 255 };
        Ok("a desktop PC", Mains.Level(out plug) == -1 && !plug && !Mains.Save && !Mains.Any);
        Mains.Fake = new byte[] { 0, 1, 80 };
        Ok("on battery", Mains.Level(out plug) == 80 && !plug && Mains.Save && Mains.Any);
        Settings.Set("batterySave", false);
        Ok("saving is turned off", !Mains.Save);
        Settings.Set("batterySave", true);
        Mains.Fake = new byte[] { 1, 8, 100 };
        Ok("charging", Mains.Level(out plug) == 100 && plug && !Mains.Save);
        Mains.Fake = new byte[] { 255, 255, 255 };
        Ok("Windows does not know", Mains.Level(out plug) == -1 && !Mains.Save);
        Same("pictures", string.Join("", new[] { 0, 9, 10, 94, 95, 100 }.Select(Mains.Icon)), "\uE850\uE850\uE851\uE859\uE83F\uE83F");
        Mains.Fake = null;
      });
      Part("headset battery", Headset);
      Part("achievements, downloads, free games", Extras);
      Part("save copies", SaveCopies);
      Part("crashes, wish list, music", CrashWishMusic);
      Part("games added to Steam by hand", SteamByHand);
      Part("emulators", Emulators);
      Part("choosing without a mouse", Choosing);
      Part("time, evening, new versions, after downloads", Later);
    Part("one tile for one game", OneTile);
    Part("newer versions, old mods", NewerVersions);
    Part("who minimized, no administrator, previous version", WhoAndBack);
    Part("release dates", Dates);
    Part("the new Epic program", NewEpic);
    Part("found music", FoundMusic);
    Part("a controller as an Xbox one", XboxPad);
    Part("the last video", LastClip);
      Part("heroic", Heroic);
      Part("not installed Steam games", NotInstalled);
      Part("collections, copy of the settings", TagsBackup);
    Part("one button: a new version", OneButton);
    Part("settings: search, back to the default, weekly copy, help", Comfort);
    Part("installed apps, removing", Leaving);
      Part("sound of a game", GameSound);
      Part("colour from the game", Colours);
      Part("own start file, programs, shared folders", OwnStart);
      Part("safety", Safety);
      Part("themes", Themes);
      Part("volume buttons", VolumeButtons);
      int seed = Array.IndexOf(a, "--seed"), n = 7;
      if (seed >= 0) int.TryParse(a[seed + 1], out n);
      int r = Array.IndexOf(a, "--rounds");
      Part("damaged files of stores", () => BadStores(r >= 0 ? int.Parse(a[r + 1]) : 120, n));
      Part("pages and random presses", () => Pages_(a.Contains("--long") ? 20000 : seed >= 0 ? 5000 : 3000, n));
    } finally {
      try {
        foreach (string f in Directory.GetFiles(box, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(box, true);
      } catch { }
    }
    Console.WriteLine(good + " checks passed, " + bad + " failed"); return bad == 0 ? 0 : 1;
  }

  static void Texts() {
    var en = L.Raw("en"); foreach (var l in L.List) {
      var d = L.Raw(l.Key);
      var miss = en.Keys.Except(d.Keys).ToList();
      var extra = d.Keys.Except(en.Keys).ToList();
      Ok(l.Key + " misses: " + string.Join(", ", miss), miss.Count == 0);
      Ok(l.Key + " has unknown: " + string.Join(", ", extra), extra.Count == 0);
      foreach (var k in en.Keys.Where(d.ContainsKey)) {
        Func<object, string> holes = v => string.Join(",", Regex.Matches(Convert.ToString(v), @"\{\w+\}").Cast<Match>()
            .Select(m => m.Value).OrderBy(x => x));
        Ok(l.Key + " placeholders differ: " + k, holes(en[k]) == holes(d[k]));
        string a = Convert.ToString(en[k]), b = Convert.ToString(d[k]);
        Ok(l.Key + " is empty or has spaces around: " + k, b != "" && b == b.Trim());
        Ok(l.Key + " is much longer: " + k + ": " + b, b.Length <= Math.Max(a.Length * 1.7, a.Length + 16));
      }
      Ok(l.Key + " Steam language", new[] { "english", "russian", "german", "spanish", "french", "polish", "brazilian", "ukrainian",
          "italian", "turkish", "schinese", "japanese", "koreana", "portuguese", "czech", "dutch" }.Contains(Convert.ToString(d["_steam"])));
    }
    var day = new DateTime(2026, 11, 7);
    foreach (var x in new[] { "en|7 November|7 November 2026", "de|7. November|7. November 2026", "es|7 de noviembre|7 de noviembre de 2026",
        "pt|7 de novembro|7 de novembro de 2026", "pl|7 listopada|7 listopada 2026", "ru|7 ноября|7 ноября 2026",
        "uk|7 листопада|7 листопада 2026", "fr|7 novembre|7 novembre 2026", "zh|11月7日|2026年11月7日" }) {
      var q = x.Split('|');
      L.Use(q[0]);
      Same("date " + q[0], L.Date(day, false).ToLowerInvariant() + "|" + L.Date(day, true).ToLowerInvariant(),
          (q[1] + "|" + q[2]).ToLowerInvariant());
    }
    L.Use("en");
    // Every text key written in the source exists
    string src = FindSource();
    if (src == null) return;
    var used = new HashSet<string>();
    foreach (string f in Directory.GetFiles(src, "*.cs"))
      foreach (Match m in Regex.Matches(File.ReadAllText(f),
          "(?:L\\.T|Head|Action_)\\(\"([\\w.]+)\"[,)]|\\w+\\|([a-z]+\\.[a-z]+)\""))
        used.Add(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
    foreach (string k in used) Ok("text is missing: " + k, en.ContainsKey(k));
    Ok("texts were found in the source", used.Count > 80);
  }
  static string FindSource() {
    for (string d = Paths.ExeDir; d != null; d = Path.GetDirectoryName(d))
      if (File.Exists(Path.Combine(d, @"src\Core.cs"))) return Path.Combine(d, "src");
    return null;
  }

  static void SettingsWork() {
    Settings.Load();
    Same("default", Settings.Bool("trailers"), true);
    Settings.Set("trailers", false);
    Settings.Set("folders", new[] { @"C:\a", @"C:\b" });
    Settings.Load();
    Same("kept", Settings.Bool("trailers"), false);
    Same("list", string.Join("|", Settings.List("folders")), @"C:\a|C:\b");
    Settings.Preset = "full";
    Same("preset", Settings.Preset, "full");
    Settings.Preset = "low";
    Ok("low turns everything off", Settings.EffectKeys.All(k => !Settings.Bool(k)));
    Settings.Preset = "balanced";
    Same("balanced", Settings.Preset, "balanced");
    Settings.Set("trailers", true);
    Same("own", Settings.Preset, "custom");
    File.WriteAllText(Paths.In("settings.json"), "{ broken");
    Settings.Load();
    Same("damaged file: the backup is used", string.Join("|", Settings.List("folders")), @"C:\a|C:\b");
    Settings.Set("trailerDelay", "abc");
    Same("wrong number", Settings.Int("trailerDelay"), 4);
    Settings.Reset();
    Same("reset keeps folders", Settings.List("folders").Count, 2);
    Settings.Set("folders", new string[0]);
    Same("weak pc", Wizard.Suggested(4, 2, 8), "low");
    Same("no graphics card", Wizard.Suggested(32, 0, 16), "low");
    Same("middle", Wizard.Suggested(8, 2, 8), "balanced");
    Same("strong", Wizard.Suggested(16, 2, 12), "full");
  }

  static void Steam() {
    string root = In("Steam"), lib = In("Lib2");
    Reg.Fake[@"SOFTWARE\Valve\Steam"] = D("SteamPath", root.Replace('\\', '/'));
    Directory.CreateDirectory(lib);
    Put(@"Steam\steamapps\libraryfolders.vdf", "\"libraryfolders\"\n{\n \"contentstatsid\" \"-12\"\n \"0\" { \"path\" \""
        + Esc(root) + "\" }\n \"1\" { \"path\" \"" + Esc(lib)
        + "\" \"apps\" { \"20\" \"5\" } }\n \"2\" { \"path\" \"Q:\\\\gone\" }\n}");
    Func<string, string, string, string> acf = (id, name, state) => "\"AppState\"\n{\n\"appid\" \"" + id + "\"\n\"name\" \""
        + name + "\"\n\"StateFlags\" \"" + state + "\"\n\"installdir\" \"dir" + id + "\"\n}";
    Put(@"Steam\steamapps\appmanifest_10.acf", acf("10", "Game \\\"Ten\\\"", "4"));
    Put(@"Steam\steamapps\appmanifest_11.acf", acf("11", "Half Downloaded", "1026"));
    Put(@"Steam\steamapps\appmanifest_12.acf", acf("12", "Proton 9.0", "4"));
    Put(@"Steam\steamapps\appmanifest_13.acf", "not a manifest {{{");
    Put(@"Lib2\steamapps\appmanifest_20.acf", acf("20", "Second Drive", "4"));
    Put(@"Lib2\steamapps\appmanifest_21.acf", acf("21", "Second Drive Soundtrack", "4"));
    Put(@"Lib2\steamapps\appmanifest_22.acf", acf("22", "Updating Game", "6"));
    Put(@"Steam\userdata\7\config\localconfig.vdf",
        "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" { \"20\" { \"LastPlayed\" \"1700000000\" \"Playtime\" \"90\" } } } } } }");
    var l = new SteamStore().Scan().OrderBy(g => g.Id).ToList();
    Same("games", string.Join("|", l.Select(g => g.Name)), "Game \"Ten\"|Second Drive|Updating Game");
    Same("hours", l[1].StoreSeconds, 5400L);
    Same("last", l[1].StoreLast, 1700000000L);
    Same("start", l[1].Uri, "steam://rungameid/20");
    Ok("folder", l[1].Dir.EndsWith(@"steamapps\common\dir20"));
  }
  static void Epic() {
    string at = @"ProgramData\Epic\EpicGamesLauncher\Data\Manifests\";
    Func<string, string, string, string> item = (app, name, more) => "{\"AppName\":\"" + app + "\",\"DisplayName\":\"" + name
        + "\",\"InstallLocation\":\"" + Esc(In("EpicGames", app))
        + "\",\"LaunchExecutable\":\"bin/g.exe\",\"CatalogNamespace\":\"ns\",\"CatalogItemId\":\"it\"" + more + "}";
    Put(at + "a.item", item("Alpha", "Alpha Game",
        ",\"AppCategories\":[\"public\",\"games\",\"applications\"],\"MainGameAppName\":\"Alpha\""));
    Put(at + "b.item", item("Dlc", "Alpha DLC", ",\"AppCategories\":[\"addons\",\"games\"],\"MainGameAppName\":\"Alpha\""));
    Put(at + "c.item", item("UE", "Unreal Engine", ",\"AppCategories\":[\"engines\"]"));
    Put(at + "d.item", item("Part", "Partly", ",\"bIsIncompleteInstall\":true"));
    Put(at + "e.item", "{{{");
    foreach (string d in new[] { "Alpha", "Dlc", "UE", "Part" }) Directory.CreateDirectory(In("EpicGames", d));
    var l = new EpicStore().Scan().ToList();
    Same("only the game", string.Join("|", l.Select(g => g.Name)), "Alpha Game");
    Same("start", l[0].Uri, "com.epicgames.launcher://apps/ns%3Ait%3AAlpha?action=launch&silent=true");
  }
  static void RegistryStores() {
    string e = Exe(@"Gog\Witch\w.exe");
    Reg.Fake[@"SOFTWARE\GOG.com\Games\1"] = D("gameName", "Witch", "path", In(@"Gog\Witch"), "exe", e, "launchParam", "-x");
    Reg.Fake[@"SOFTWARE\GOG.com\Games\2"] = D("gameName", "Witch DLC", "exe", e, "dependsOn", "1");
    Reg.Fake[@"SOFTWARE\GOG.com\Games\3"] = D("gameName", "Deleted", "exe", In("no.exe"));
    var l = new GogStore().Scan().ToList();
    Same("gog", string.Join("|", l.Select(g => g.Name + g.Args)), "Witch-x");
    Exe(@"Ubi\Assassin\a.exe");
    Reg.Fake[@"SOFTWARE\Ubisoft\Launcher\Installs\55"] = D("InstallDir", In(@"Ubi\Assassin").Replace('\\', '/') + "/");
    Reg.Fake[Uninstall.Key + @"\Uplay Install 55"] = D("DisplayName", "Assassin 55");
    l = new UbisoftStore().Scan().ToList();
    Same("ubisoft", l[0].Name + l[0].Uri, "Assassin 55uplay://launch/55/0");
    Exe(@"Ea\Race\Race.exe");
    Exe(@"Ea\Race\__Installer\Touchup.exe");
    Reg.Fake[@"SOFTWARE\EA Games\Race"] = D("Install Dir", In(@"Ea\Race") + "\\", "DisplayName", "Race™");
    l = new EaStore().Scan().ToList();
    Same("ea", l[0].Name + Path.GetFileName(l[0].Exe), "Race™Race.exe");
    Exe(@"Rock\V\GTA5.exe", 900);
    Exe(@"Rock\V\PlayGTAV.exe", 90);
    Reg.Fake[@"SOFTWARE\Rockstar Games\Grand Theft Auto V"] = D("InstallFolder", In(@"Rock\V"));
    Reg.Fake[@"SOFTWARE\Rockstar Games\Launcher"] = D("InstallFolder", In("Rock"));
    l = new RockstarStore().Scan().ToList();
    Same("rockstar", l.Count + Path.GetFileName(l[0].Exe), "1PlayGTAV.exe");
  }
  static void Xbox() {
    // Known pairs of publisher and hash, the same for every Windows
    Same("microsoft", XboxStore.Family("Microsoft.MinecraftUWP",
        "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"),
        "Microsoft.MinecraftUWP_8wekyb3d8bbwe");
    var b = Encoding.ASCII.GetBytes("RGBX").Concat(new byte[] { 1, 0, 0, 0 }).Concat(Encoding.Unicode.GetBytes("My\\Xbox\0"))
        .ToArray();
    Same("gaming root", XboxStore.RootFrom(b), "My\\Xbox");
    Ok("wrong file", XboxStore.RootFrom(new byte[20]) == null);
    Directory.CreateDirectory(In("DriveX"));
    File.WriteAllBytes(In("DriveX", ".GamingRoot"), b);
    string c = "<?xml version=\"1.0\"?><Game configVersion=\"1\"><Identity Name=\"Pub.Halo\" Publisher=\"CN=X\" Version=\"1.0.0.0\"/><ExecutableList><Executable Name=\"bin/halo.exe\" Id=\"Play\"/></ExecutableList><ShellVisuals DefaultDisplayName=\"{0}\"/></Game>";
    Put(@"DriveX\XboxGames\One\Content\MicrosoftGame.config", c.Replace("{0}", "Halo One"));
    Put(@"DriveX\My\Xbox\Folder Name\Content\MicrosoftGame.config", c.Replace("{0}", "ms-resource:Name")
        .Replace("Pub.Halo", "Pub.Two"));
    Directory.CreateDirectory(In(@"DriveX\XboxGames\Empty"));
    var l = new XboxStore().Scan().ToList();
    Same("games", string.Join("|", l.Select(g => g.Name)), "Halo One|Folder Name");
    Ok("start " + l[0].Uri, Regex.IsMatch(l[0].Uri, @"^shell:AppsFolder\\Pub\.Halo_[0-9a-z]{13}!Play$"));
  }
  static void UninstallStores() {
    string e = Exe(@"Bnet\Diablo\Diablo Launcher.exe");
    Reg.Fake[Uninstall.Key + @"\Diablo"] = D("DisplayName", "Diablo", "InstallLocation", In(@"Bnet\Diablo"), "DisplayIcon", e,
        "UninstallString", "\"C:\\ProgramData\\Battle.net\\Agent\\Blizzard Uninstaller.exe\" --lang=enUS --uid=diablo3 --displayname=\"Diablo\"");
    Reg.Fake[Uninstall.Key + @"\Other"] = D("DisplayName", "Other", "UninstallString", "C:\\other.exe");
    var l = new BattleNetStore().Scan().ToList();
    Same("battle.net", string.Join("|", l.Select(g => g.Id + g.Name)), "battlenet:diablo3Diablo");
    Directory.CreateDirectory(In(@"Amz\Quest"));
    Reg.Fake[Uninstall.Key + @"\AmazonGames/Quest"] = D("DisplayName", "Quest", "InstallLocation", In(@"Amz\Quest"),
        "UninstallString", "\"C:\\x\\Amazon Game Remover.exe\" -m Game -p amzn1.adg.product.77");
    l = new AmazonStore().Scan().ToList();
    Same("amazon", l[0].Uri, "amazon-games://play/amzn1.adg.product.77");
  }
  static void RiotItch() {
    string c = Exe(@"Riot\RiotClientServices.exe");
    Directory.CreateDirectory(In(@"Riot\VALORANT"));
    Put(@"ProgramData\Riot Games\RiotClientInstalls.json", "{\"rc_default\":\"" + c.Replace('\\', '/') + "\"}");
    Put(@"ProgramData\Riot Games\Metadata\valorant.live\valorant.live.product_settings.yaml",
        "locale: en\nproduct_install_full_path: \"" + In(@"Riot\VALORANT").Replace('\\', '/') + "\"\n");
    var l = new RiotStore().Scan().ToList();
    Same("riot", l[0].Name + l[0].Args, "VALORANT--launch-product=valorant --launch-patchline=live");
    Exe(@"AppData\itch\apps\jam\jam.exe");
    string r = In(@"AppData\itch\apps\jam\.itch\receipt.json.gz");
    Directory.CreateDirectory(Path.GetDirectoryName(r));
    using (var z = new GZipStream(File.Create(r), CompressionMode.Compress)) {
      var b = Encoding.UTF8.GetBytes("{\"game\":{\"id\":9,\"title\":\"Jam Game\",\"classification\":\"game\"}}");
      z.Write(b, 0, b.Length);
    }
    l = new ItchStore().Scan().ToList();
    Same("itch", l[0].Id + l[0].Name, "itch:9Jam Game");
  }

  [System.Runtime.InteropServices.DllImport("winsqlite3.dll")]
  static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
  [System.Runtime.InteropServices.DllImport("winsqlite3.dll")]
  static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr a, IntPtr b, IntPtr c);
  [System.Runtime.InteropServices.DllImport("winsqlite3.dll")] static extern int sqlite3_close_v2(IntPtr db);
  // Writes a real database. The answer is still open, as if the store were running
  static IntPtr Base(string file, string sql) {
    Directory.CreateDirectory(Path.GetDirectoryName(In(file)));
    IntPtr db;
    Same("new database", sqlite3_open_v2(Encoding.UTF8.GetBytes(In(file) + "\0"), out db, 6, IntPtr.Zero), 0);
    Same("tables", sqlite3_exec(db, Encoding.UTF8.GetBytes(sql + "\0"), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero), 0);
    return db;
  }
  static string Q(string s) { return "'" + s.Replace("'", "''") + "'"; }
  static void Databases() {
    Exe(@"Lib2\far-game\bin\far.exe");
    Exe(@"Lib2\far-game\other.exe", 900);
    Exe(@"Own Place\Näher\n.exe");
    Directory.CreateDirectory(In(@"Lib2\web-game"));
    Exe(@"Lib2\tool\tool.exe");
    string sql = "PRAGMA journal_mode=WAL; CREATE TABLE caves(id TEXT, game_id INTEGER, seconds_run INTEGER, verdict TEXT,"
        + " install_location_id TEXT, install_folder_name TEXT, custom_install_folder TEXT);"
        + "CREATE TABLE install_locations(id TEXT, path TEXT); CREATE TABLE games(id INTEGER, title TEXT, classification TEXT);"
        + "INSERT INTO install_locations VALUES('L'," + Q(In("Lib2")) + ");"
        + "INSERT INTO games VALUES(1,'Far Game','game'),(2,'Näher ★','game'),(3,'Web','game'),(4,'Tool','tool'),(5,'Gone','game');"
        + "INSERT INTO caves VALUES('a',1,7300,'{\"candidates\":[{\"path\":\"..\\\\tool\\\\tool.exe\"},{\"path\":\"bin/far.exe\"}]}','L','far-game',''),"
        + "('b',2,NULL,NULL,NULL,''," + Q(In(@"Own Place\Näher")) + "),('c',3,0,'','L','web-game',''),('d',4,0,'','L','tool',''),"
        + "('e',5,0,'','L','not-there','');";
    IntPtr db = Base(@"AppData\itch\db\butler.db", sql);
    var l = new ItchStore().Scan().ToList();
    Same("itch in other folders", string.Join("|", l.Select(g => g.Name + "=" + Path.GetFileName(g.Exe) + g.StoreSeconds)),
        "Far Game=far.exe7300|Näher ★=n.exe0|Jam Game=jam.exe0");
    Same("the next change is seen", sqlite3_exec(db, Encoding.UTF8.GetBytes("UPDATE caves SET seconds_run=8000 WHERE id='a'\0"),
        IntPtr.Zero, IntPtr.Zero, IntPtr.Zero), 0);
    Same("time", new ItchStore().Scan().First().StoreSeconds, 8000L);
    sqlite3_close_v2(db);
    Directory.CreateDirectory(In(@"Amz\Two"));
    sqlite3_close_v2(Base(@"LocalData\Amazon Games\Data\Games\Sql\GameInstallInfo.sqlite",
        "CREATE TABLE DbSet(Id TEXT, InstallDirectory TEXT, Installed INTEGER, ProductTitle TEXT);"
        + "INSERT INTO DbSet VALUES('amzn1.adg.product.77'," + Q(In(@"Amz\Quest")) + ",1,'Quest'),"
        + "('amzn1.adg.product.78'," + Q(In(@"Amz\Two")) + ",1,'Two'),('amzn1.adg.product.79'," + Q(In("Amz")) + ",0,'Not here'),"
        + "('bad id\" x'," + Q(In("Amz")) + ",1,'Bad');"));
    l = new AmazonStore().Scan().ToList();
    Same("amazon from both places", string.Join("|", l.Select(g => g.Name + g.Uri.Substring(20))),
        "Questamzn1.adg.product.77|Twoamzn1.adg.product.78");
    sqlite3_close_v2(Base(@"ProgramData\GOG.com\Galaxy\storage\galaxy-2.0.db", "CREATE TABLE GameTimes(userId INTEGER, releaseKey TEXT,"
        + " minutesInGame INTEGER); CREATE TABLE LastPlayedDates(userId INTEGER, gameReleaseKey TEXT, lastPlayedDate TEXT);"
        + "INSERT INTO GameTimes VALUES(1,'gog_1',90),(1,'steam_1',5),(1,'gog_77',8);"
        + "INSERT INTO LastPlayedDates VALUES(1,'gog_1','2025-03-04 05:06:07');"));
    var gog = new GogStore().Scan().First();
    Same("time from gog galaxy", gog.StoreSeconds + "|" + gog.StoreLast, "5400|1741064767");
    Same("no such table", Lite.Rows(In(@"AppData\itch\db\butler.db"), "SELECT * FROM nothing").Count, 0);
    Put("broken.db", "this is not a database, only a text that is long enough to be opened as one");
    Same("a damaged database", Lite.Rows(In("broken.db"), "SELECT * FROM caves").Count, 0);
    Same("no database", Lite.Rows(In("none.db"), "SELECT 1").Count, 0);
    Ok("copies are cleaned up", Directory.GetFiles(Path.GetTempPath(), "yakl-*.db*").Length == 0);
  }
  static byte[] Field(int n, byte[] v) {
    var r = new List<byte> { (byte)(n << 3 | 2) };
    int left = v.Length;
    while (left > 127) { r.Add((byte)(left & 127 | 128)); left >>= 7; }
    r.Add((byte)left);
    return r.Concat(v).ToArray();
  }
  static byte[] Install(string uid, string dir, int installed) {
    var one = Field(1, Encoding.UTF8.GetBytes(uid)).Concat(Field(2, Encoding.UTF8.GetBytes("code")))
        .Concat(Field(3, Field(1, Encoding.UTF8.GetBytes(dir.Replace('\\', '/')))))
        .Concat(Field(4, Field(1, new byte[] { 8, (byte)installed, 16, 1 })));
    return Field(1, one.ToArray());
  }
  static void ProductDb() {
    Exe(@"Bnet\Overwatch\Overwatch.exe");
    Exe(@"Bnet\World of Warcraft\_retail_\Wow.exe");
    Exe(@"Bnet\World of Warcraft\_classic_\WowClassic.exe");
    Exe(@"Bnet\Half\half.exe");
    var db = Install("prometheus", In(@"Bnet\Overwatch"), 1).Concat(Install("wow", In(@"Bnet\World of Warcraft"), 1))
        .Concat(Install("wow_classic", In(@"Bnet\World of Warcraft"), 1)).Concat(Install("fenris", In(@"Bnet\Half"), 0))
        .Concat(Install("agent", In("Bnet"), 1)).Concat(Install("diablo3", In(@"Bnet\Diablo"), 1)).ToArray();
    Directory.CreateDirectory(In(@"ProgramData\Battle.net\Agent"));
    File.WriteAllBytes(In(@"ProgramData\Battle.net\Agent\product.db"), db);
    var l = new BattleNetStore().Scan().ToList();
    Same("both sources", string.Join("|", l.Select(g => g.Name + "=" + Path.GetFileName(g.Exe) + g.Args)),
        "Diablo=Diablo Launcher.exe|Overwatch=Overwatch.exe|World of Warcraft=Wow.exe|World of Warcraft Classic=WowClassic.exe");
    string client = Exe(@"Bnet\Client\Battle.net.exe");
    Reg.Fake[Uninstall.Key + @"\Battle.net"] = D("DisplayName", "Battle.net", "InstallLocation", In(@"Bnet\Client"),
        "UninstallString", "\"C:\\ProgramData\\Battle.net\\Agent\\Blizzard Uninstaller.exe\" --lang=enUS --uid=battle.net --displayname=\"B\"");
    l = new BattleNetStore().Scan().ToList();
    Same("started by the client", string.Join("|", l.Select(g => g.Args)),
        "--exec=\"launch D3\"|--exec=\"launch Pro\"|--exec=\"launch WoW\"|--exec=\"launch WoW_wow_classic\"");
    Ok("the client is not the game", l.All(g => g.Exe == client && g.Client));
    Same("language in the name", BattleNetStore.Product("s2_engb")[2], "StarCraft II");
    Ok("unknown", BattleNetStore.Product("agent_beta") == null && BattleNetStore.Product("") == null);
    int bad = 0;
    for (int k = 0; k < db.Length; k += 3) try { BattleNetStore.Places(db.Take(k).ToArray()); } catch (InvalidDataException) { bad++; }
    Ok("cut off anywhere: a clear error, no crash", bad > 0);
    File.WriteAllBytes(In(@"ProgramData\Battle.net\Agent\product.db"), db.Take(50).ToArray());
    Same("a damaged file", new BattleNetStore().Scan().Count(), 1);
    Reg.Fake.Remove(Uninstall.Key + @"\Battle.net");
    File.Delete(In(@"ProgramData\Battle.net\Agent\product.db"));
  }
  static void OtherRecords() {
    Exe(@"Ea\Apex\big.exe", 900);
    Exe(@"Ea\Apex\start.exe");
    Exe(@"Ea\Apex\trial.exe");
    Put(@"Ea\Apex\__Installer\installerdata.xml", "<?xml version=\"1.0\"?><DiPManifest><runtime><launcher uid=\"1\"><filePath>[HKEY_LOCAL_MACHINE\\SOFTWARE\\Respawn\\Apex\\Install Dir]trial.exe</filePath><trial>1</trial></launcher><launcher uid=\"2\"><filePath>[HKEY_LOCAL_MACHINE\\SOFTWARE\\Respawn\\Apex\\Install Dir]start.exe</filePath><trial>0</trial></launcher></runtime></DiPManifest>");
    Reg.Fake[Uninstall.Key + @"\{ea-1}"] = D("DisplayName", "Apex", "InstallLocation", In(@"Ea\Apex") + "\\",
        "UninstallString", "\"C:\\Program Files\\Common Files\\EAInstaller\\Apex\\Cleanup.exe\" uninstall_game -autologging");
    Same("ea of another studio", string.Join("|", new EaStore().Scan().Select(g => g.Id + "=" + Path.GetFileName(g.Exe))),
        "ea:Race=Race.exe|ea:apex=start.exe");
    Exe(@"Rock\RDR2\RDR2.exe");
    Exe(@"Rock\RDR2\bigger.exe", 900);
    Reg.Fake[Uninstall.Key + @"\{rs-1}"] = D("DisplayName", "Red Dead Redemption 2", "InstallLocation", In(@"Rock\RDR2"),
        "UninstallString", "\"C:\\Program Files\\Rockstar Games\\Launcher\\Launcher.exe\" -enableFullMode -uninstall=rdr2");
    Reg.Fake[Uninstall.Key + @"\Rockstar Games Launcher"] = D("DisplayName", "Rockstar Games Launcher",
        "InstallLocation", In("Rock"), "UninstallString", "\"C:\\Program Files\\Rockstar Games\\Launcher\\uninstall.exe\"");
    Same("rockstar", string.Join("|", new RockstarStore().Scan().Select(g => g.Name + "=" + Path.GetFileName(g.Exe))),
        "Grand Theft Auto V=PlayGTAV.exe|Red Dead Redemption 2=RDR2.exe");
    string at = @"ProgramData\Epic\EpicGamesLauncher\Data\Manifests\";
    Func<string, string, string> item = (dir, cats) => "{\"AppName\":\"Moved\",\"DisplayName\":\"" + dir + "\",\"InstallLocation\":\""
        + Esc(In("EpicGames", dir)) + "\",\"AppCategories\":[" + cats + "]}";
    Directory.CreateDirectory(In("EpicGames", "Old"));
    Directory.CreateDirectory(In("EpicGames", "New"));
    Put(at + "m1.item", item("Old", "\"public\",\"applications\""));
    Put(at + "m2.item", item("New", "\"public\",\"applications\""));
    Put(at + "m3.item", "{\"AppName\":\"Lost\",\"DisplayName\":\"Lost\",\"InstallLocation\":\"C:\\\\No\\\\Way\",\"AppCategories\":[\"games\"]}");
    Put(at + "m4.item", "{\"AppName\":\"Gone\",\"DisplayName\":\"Gone\",\"InstallLocation\":\"C:\\\\No\\\\Way\",\"AppCategories\":[\"games\"]}");
    Put(@"ProgramData\Epic\UnrealEngineLauncher\LauncherInstalled.dat", "{\"InstallationList\":[{\"AppName\":\"Moved\",\"InstallLocation\":\""
        + Esc(In("EpicGames", "New")) + "\"},{\"AppName\":\"Lost\",\"InstallLocation\":\"" + Esc(In("EpicGames", "Old")) + "\"}]}");
    Same("epic: the right place", string.Join("|", new EpicStore().Scan().Select(g => g.Name + "=" + Path.GetFileName(g.Dir))),
        "Alpha Game=Alpha|New=New|Lost=Old");
  }
  static void FolderGames() {
    string root = In("Games");
    Exe(@"Games\Space.Trader.v1.2-GRP\SpaceTrader.exe", 300);
    Exe(@"Games\Space.Trader.v1.2-GRP\unins000.exe", 3000);
    Exe(@"Games\Space.Trader.v1.2-GRP\_Redist\vcredist_x64.exe", 9000);
    Exe(@"Games\Unreal One\UnrealOne.exe", 200);
    Exe(@"Games\Unreal One\Game\Binaries\Win64\Game-Win64-Shipping.exe", 5000);
    Exe(@"Games\Unity Thing\thing.exe", 600);
    Directory.CreateDirectory(In(@"Games\Unity Thing\thing_Data"));
    Exe(@"Games\Unity Thing\UnityCrashHandler64.exe", 1000);
    Exe(@"Games\Known\k.exe");
    Directory.CreateDirectory(In(@"Games\Only Music"));
    Put(@"Games\Only Music\a.txt", "x");
    string fresh = Exe(@"Games\Installing Now\big.exe", 2000);
    File.SetCreationTime(fresh, DateTime.Now);
    File.SetLastWriteTime(fresh, DateTime.Now);
    var l = Folders.Scan(new[] { root, In("nothing") }, new List<string> { In(@"Games\Known") });
    Same("found", string.Join("|", l.Select(g => g.Name).OrderBy(x => x)), "Space Trader|Unity Thing|Unreal One");
    Func<string, string> exe = n => Path.GetFileName(l.First(g => g.Name == n).Exe);
    Same("not the uninstaller", exe("Space Trader"), "SpaceTrader.exe");
    Same("unity", exe("Unity Thing"), "thing.exe");
    Same("unreal", exe("Unreal One"), "UnrealOne.exe");
    Same("spaces", Folders.Pretty("Baldur's Gate 3"), "Baldur's Gate 3");
    Same("number stays", Folders.Pretty("Portal 2"), "Portal 2");
    Same("year stays", Folders.Pretty("Cyberpunk 2077"), "Cyberpunk 2077");
    Same("underscores", Folders.Pretty("my_little_game"), "my little game");
    Same("brackets", Folders.Pretty("Game [RUS] (2020)"), "Game");
    Ok("under", Folders.Under(@"C:\Games\A\b.exe", @"C:\games\a\"));
    Ok("similar name is another folder", !Folders.Under(@"C:\Games\AB\b.exe", @"C:\Games\A"));
    Same("whole drive", Folders.Wrong(@"C:\"), "folder.drive");
    Same("windows", Folders.Wrong(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), "folder.system");
    Same("good", Folders.Wrong(root), null);
  }

  static void LibraryWork() {
    Settings.Set("folders", new[] { In("Games") });
    Library.Load();
    Library.Scan();
    var all = Library.All;
    Ok("all stores together: " + all.Count, all.Count >= 14);
    Ok("every game has its own id", all.Select(g => g.Id).Distinct().Count() == all.Count);
    Ok("every game can be started", all.All(g => g.Startable));
    var x = Library.Find("steam:20");
    x.Fav = true;
    x.OwnName = "My name";
    x.Seconds = 9999;
    Library.Keep(x);
    Library.Scan();
    Library.Load();
    var y = Library.Find("steam:20");
    Ok("changes survive", y.Fav && y.Title == "My name" && y.Played == 9999);
    y.Hidden = true;
    Library.Keep(y);
    Ok("hidden", Library.Games().All(g => g.Id != "steam:20") && Library.Hidden.Count == 1);
    y.Hidden = false;
    Library.Keep(y);
    Exe(@"Games\Brand New\new.exe");
    Same("one new game", Library.Scan(), 1);
    Same("the new one goes first", Library.Games("recent")[0].Name, "Brand New");
    Stores.Toggle("gog");
    Library.Scan();
    Ok("a store can be turned off", Library.All.All(g => g.Store != "gog"));
    Stores.Toggle("gog");
    Library.Scan();
    Ok("and on again", Library.All.Any(g => g.Store == "gog"));
    // A disk that is unplugged for a while
    Func<string, long> added = n => Library.All.First(g => g.Name == n).Added;
    long back = added(Library.All.First(g => g.Store == "gog").Name);
    Same("games of a store that was off are not new", back, 0L);
    Exe(@"Games\On a card\card.exe");
    Exe(@"Games\Removed\removed.exe");
    Same("two new ones", Library.Scan(), 2);
    foreach (string n in new[] { "On a card", "Removed" }) Ok("a mark", added(n) > 0);
    Library.Load();
    Func<string, string> dirOf = n => Library.All.First(g => g.Name == n).Dir;
    string card = dirOf("Space Trader"), hold = In("Card"), thing = dirOf("Unity Thing");
    Same("an old one", added("Space Trader"), 0L);
    Library.There = r => false;
    Directory.Move(card, hold);
    Library.Scan();
    Ok("unplugged", Library.All.All(g => g.Name != "Space Trader"));
    Library.Load();
    Library.There = Directory.Exists;
    Directory.Move(hold, card);
    Same("plugged in again", Library.Scan(), 0);
    Same("and it is not new", added("Space Trader"), 0L);
    Directory.Move(thing, hold);
    Library.Scan();
    Directory.Move(hold, thing);
    Same("installed again", Library.Scan(), 1);
    Ok("is new", added("Unity Thing") > 0);
    foreach (var n in new[] { "On a card", "Removed" }) Directory.Delete(In(@"Games\" + n), true);
    Library.Scan();
    // Names of games that are added by hand
    string hole = Path.GetDirectoryName(Exe(@"Deep Hole\Game.exe")), low = Path.GetDirectoryName(Exe(@"Deep_Hole_v1.2\nw.exe"));
    foreach (var n in new[] {
      new[] { @"D:\Games\Deep Hole\DeepHole.exe", "BootstrapPackagedGame", "DeepHole" }, new[] { hole + @"\Game.exe", "Unity", "Deep Hole" },
      new[] { low + @"\nw.exe", "nw.js", "Deep Hole" }, new[] { @"D:\X\DeepHole-Win64-Shipping.exe", "", "DeepHole" },
      new[] { @"D:\X\a.exe", " Deep Hole ", "Deep Hole" }, new[] { @"D:\X\a.exe", "Unity of Command", "Unity of Command" },
      new[] { @"D:\X\a.exe", "Gamedec", "Gamedec" }, new[] { @"D:\X\a.exe", "Game of Life", "Game of Life" }, new[] { @"C:\game.exe", "Game", "game" },
      new[] { @"D:\X\a.exe", "Launcher of Doom", "Launcher of Doom" }, new[] { hole + @"\start.bat", null, "Deep Hole" }
    }) Same("name of " + n[0] + " " + n[1], Library.NameOf(n[0], n[1]), n[2]);
    var t = Library.Twins(new List<Game> {
      new Game { Id = "s", Store = "steam", Dir = @"D:\S\GTA" }, new Game { Id = "r", Store = "rockstar", Dir = @"d:\s\gta\" },
      new Game { Id = "o", Store = "ea", Dir = @"D:\S\GTA2" }
    });
    Same("the same folder in two stores is one game", string.Join("", t.Select(g => g.Id)), "so");
    var m = Library.AddFile(Exe(@"Hand\tool.exe"), false);
    Ok("by hand", m != null && Library.Find(m.Id) != null);
    Ok("not twice", Library.AddFile(In(@"Hand\tool.exe"), false) == null);
    Library.RemoveManual(m);
    Ok("removed", Library.Find(m.Id) == null && File.Exists(In(@"Hand\tool.exe")));
    Library.PutBack(m);
    Library.Load();
    Ok("put back", Library.Find(m.Id) != null);
    Ok("a bad link is refused", Library.AddFile(Put(@"Hand\bad.url", "[InternetShortcut]\r\nURL=file:///C:/x.exe"),
        false) == null);
    Ok("a text file is refused", Library.AddFile(Put(@"Hand\a.txt", ""), false) == null);
    File.WriteAllText(Paths.In("cache", "games.json"), "[[");
    File.Delete(Paths.In("cache", "games.json.bak"));
    Library.Load();
    Ok("damaged cache does not break the start", Library.All.Count >= 1);
    Library.Scan();
    Same("missing game", Runner.Start(new Game { Id = "q", Name = "q", Exe = In("gone.exe"), Dir = box }), "run.missing");
  }

  static void Controllers() {
    var x = Pads.FromX(0x1000 | 0x0001 | 0x0100, 200, 0, 32767, 32767, 0, 0);
    Same("xbox", x.B, Btn.South | Btn.Up | Btn.LB | Btn.LT);
    Ok("stick up is negative", x.LY < -.9f && x.LX > .9f);
    int bat = -1;
    bool ch = false;
    PadState s;
    var r = new byte[64];
    r[0] = 1;
    r[1] = 0;
    r[2] = 128;
    r[3] = r[4] = 128;
    r[8] = 0x20 | 2;
    r[9] = 1 | 0x20;
    r[53] = 0x07;
    Ok("dualsense usb", Pads.FromSony(r, 64, false, out s, ref bat, ref ch));
    Same("buttons", s.B, Btn.South | Btn.Right | Btn.LB | Btn.Start);
    Same("battery", bat, 75);
    Ok("left", s.LX < -.9f);
    r = new byte[78];
    r[0] = 0x31;
    r[2] = r[3] = r[4] = r[5] = 128;
    r[9] = 0x40 | 8;
    r[54] = 0x18;
    Ok("dualsense bluetooth", Pads.FromSony(r, 78, false, out s, ref bat, ref ch));
    Same("circle", s.B, Btn.East);
    Ok("charging " + bat, ch && bat == 85);
    r = new byte[10];
    r[0] = 1;
    r[1] = r[2] = r[3] = r[4] = 128;
    r[5] = 0x80 | 4;
    Ok("dualsense short report", Pads.FromSony(r, 10, false, out s, ref bat, ref ch));
    Same("triangle and down", s.B, Btn.North | Btn.Down);
    r = new byte[64];
    r[0] = 1;
    r[5] = 0x10 | 6;
    r[7] = 1;
    r[30] = 0x18;
    Pads.FromSony(r, 64, true, out s, ref bat, ref ch);
    Same("dualshock 4", s.B, Btn.West | Btn.Left | Btn.Guide);
    Same("ds4 battery", bat, 80);
    r = new byte[78];
    r[0] = 0x11;
    r[7] = 0x20 | 8;
    r[8] = 2;
    Pads.FromSony(r, 78, true, out s, ref bat, ref ch);
    Same("dualshock 4 bluetooth", s.B, Btn.South | Btn.RB);
    Ok("other reports are ignored", !Pads.FromSony(new byte[] { 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, 11, false, out s, ref bat,
        ref ch));
    Same("model usb", Pads.SonyModel(@"\\?\hid#vid_054c&pid_0ce6&mi_03#8&1#{x}"), "DualSense");
    Same("audio part of the pad", Pads.SonyModel(@"\\?\hid#vid_054c&pid_0ce6&mi_00#8&1#{x}"), null);
    Same("model bluetooth", Pads.SonyModel(@"\\?\hid#{00001124}_vid&0002054c_pid&09cc#8#{x}"), "DualShock 4");
    Same("other maker", Pads.SonyModel(@"\\?\hid#vid_045e&pid_0ce6#1"), null);
    Same("hat up-right", Pads.Hat(4500), Btn.Up | Btn.Right);
    Same("hat rest", Pads.Hat(-1), Btn.None);
    Same("nintendo", Pads.FromRaw(1, Pads.MapOf("057e2009")), Btn.South);
    // Known models: 8BitDo Pro 2 counts its buttons in its own way, F310 has triggers that are not buttons
    Same("8bitdo", Pads.FromRaw(1 << 1, Pads.MapOf("2dc86003")) + "|" + Pads.FromRaw(1 << 11, Pads.MapOf("2dc86003")), "South|Start");
    Same("triggers are not buttons", Pads.FromRaw(1 << 6, Pads.MapOf("046dc21d")), Btn.Select);
    Same("its name", Pads.ModelName("2dc86003"), "8BitDo Pro 2");
    Same("no name", Pads.ModelName("12340001"), "");
    Same("pictures", Pads.KindOf("057e2009") + Pads.KindOf("054c0268") + Pads.KindOf("12340001"), "nintendopsgeneric");
    Same("generic", Pads.FromRaw(2, Pads.MapOf("12340001")), Btn.South);
    Pads.SaveMap("12340001", new Dictionary<Btn, int> { { Btn.South, 7 } });
    Settings.Load();
    Same("own buttons survive", Pads.FromRaw(128, Pads.MapOf("12340001")), Btn.South);
    Pads.SaveMap("12340001", null);
    Same("and return", Pads.FromRaw(2, Pads.MapOf("12340001")), Btn.South);
    Pads.Read();
  }
  static void Actions() {
    var p = new PadReader();
    var t = new DateTime(2026, 1, 1);
    Func<Btn, float, double, bool, string> go = (b, lx, ms, swap) => string.Join(",",
        p.Feed(new PadState { B = b, LX = lx }, t.AddMilliseconds(ms), swap, .35f));
    Same("held from before", go(Btn.South, 0, 0, false), "");
    Same("released", go(0, 0, 10, false), "");
    Same("press", go(Btn.South, 0, 20, false), "Ok");
    Same("no repeat for buttons", go(Btn.South, 0, 2000, false), "");
    go(0, 0, 2010, false);
    Same("swapped", go(Btn.East, 0, 2020, true), "Ok");
    go(0, 0, 2030, false);
    Same("stick", go(0, .9f, 3000, false), "Right");
    Same("wait", go(0, .9f, 3300, false), "");
    Same("repeat", go(0, .9f, 3390, false), "Right");
    Same("edge does not flicker", go(0, .3f, 3395, false), "");
    Same("centre", go(0, 0, 3500, false), "");
    // Pressed when the launcher came to the front: nothing happens, and everything else works
    p.Armed = false;
    Same("A and left are held", go(Btn.South, -.9f, 4000, false), "");
    Same("still held", go(Btn.South, -.9f, 6000, false), "");
    Same("another button", go(Btn.South | Btn.East, -.9f, 6010, false), "Back");
    Same("the cross", go(Btn.South | Btn.Up, -.9f, 6020, false), "Up");
    Same("left again without a release", go(Btn.South, -.9f, 6030, false), "");
    Same("all released", go(0, 0, 6040, false), "");
    Same("now they count", go(Btn.South, -.9f, 6050, false), "Left,Ok");
    go(0, 0, 6060, false);
    p.Armed = false;
    var hold = new PadState { B = Btn.R3, LY = 1 };
    p.Feed(hold, t.AddMilliseconds(7000), false, .35f);
    Ok("a switch that stays pressed does not lock the keyboard", !p.Echo(hold, t.AddMilliseconds(7010), .35f));
    hold.B |= Btn.South;
    Ok("a real press does", p.Echo(hold, t.AddMilliseconds(7020), .35f));
    // A wheel with pedals beside a controller
    var rest = new Rest();
    Func<Btn, float, float, double, string> wheel = (b, x, y, ms) => {
      var s = rest.Clean(new PadState { B = b, LX = x, LY = y }, t.AddMilliseconds(ms));
      var c = System.Globalization.CultureInfo.InvariantCulture;
      return s.B + " " + s.LX.ToString(c) + " " + s.LY.ToString(c);
    };
    Same("a pedal and a gear", wheel(Btn.North, 0, 1, 0), "None 0 0");
    Same("the wheel turns", wheel(Btn.North, -1, 1, 10), "None -1 0");
    Same("another button", wheel(Btn.North | Btn.South, 0, 1, 20), "South 0 0");
    Same("the pedal goes down", wheel(Btn.North, 0, .1f, 30) + wheel(Btn.North, 0, -1, 500) + wheel(Btn.North, 0, 0, 900), "None 0 0None 0 0None 0 0");
    Same("the gear was released", wheel(0, 0, 1, 1000) + "|" + wheel(Btn.North, 0, 1, 1010), "None 0 0|North 0 0");
    // A controller that says nothing before its first press looks the same for a moment
    rest = new Rest();
    Same("silent", wheel(0, -1, -1, 0), "None 0 0");
    Same("in the middle", wheel(0, 0, 0, 100) + "|" + wheel(0, .1f, 0, 1200), "None 0 0|None 0.1 0");
    Same("a stick", wheel(0, 1, 1, 1300), "None 1 1");
    Same("cross wins over the stick", PadReader.Direction(new PadState { B = Btn.Up, LX = 1 }, .35f), Act.Up);
    Same("glyph", HintBar.Sign(Act.Ok, "ps", false), "✕");
    Same("glyph swapped", HintBar.Sign(Act.Ok, "nintendo", true), "A");
    foreach (string k in new[] { "xbox", "ps", "nintendo", "keys" })
      foreach (Act a in new[] { Act.Ok, Act.Back, Act.Menu, Act.Search, Act.PrevTab, Act.NextTab, Act.Settings })
        Ok("sign " + k + a, HintBar.Sign(a, k, false) != "");
  }

  static byte[] Box(string tag, params byte[][] inside) {
    var body = inside.SelectMany(x => x).ToArray();
    int n = body.Length + 8;
    return new[] {
      (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n
    }.Concat(Encoding.ASCII.GetBytes(tag)).Concat(body).ToArray();
  }
  static void Trailers() {
    string m = "#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=1,CODECS=\"avc1.64\",RESOLUTION=640x360\nv360.m3u8?t=1\n#EXT-X-STREAM-INF:BANDWIDTH=2,CODECS=\"avc1.64\",RESOLUTION=1920x1080\nv1080.m3u8\n#EXT-X-STREAM-INF:BANDWIDTH=3,CODECS=\"av01\",RESOLUTION=1280x720\nav.m3u8\n#EXT-X-STREAM-INF:BANDWIDTH=9,CODECS=\"avc1\",RESOLUTION=3840x2160\n4k.m3u8\n";
    Same("best", Hls.Variant(m, 1080), "v1080.m3u8");
    Same("for a slow pc", Hls.Variant(m, 720), "v360.m3u8");
    Same("strange address", Hls.Variant("#EXT-X-STREAM-INF:avc1,RESOLUTION=1x720\nhttp://evil/x", 1080), null);
    string h;
    var p = Hls.Plan("#EXTM3U\n#EXT-X-MAP:URI=\"init.m4s\"\n#EXTINF:4.0,\na1.m4s\n#EXTINF:4.0,\na2.m4s\n#EXTINF:4.0,\na3.m4s\n",
        8, out h);
    Same("plan", h + string.Join("", p), "init.m4sa1.m4sa2.m4s");
    Same("the sound", Hls.Sound("#EXTM3U\n#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"a\",URI=\"a4.m3u8\"\n"), "a4.m3u8");
    Same("no sound", Hls.Sound("#EXTM3U\n#EXT-X-MEDIA:TYPE=AUDIO,URI=\"../../a\"\n"), null);
    Func<string, byte[][], byte[]> box = (tag, l) => {
      var q = l.SelectMany(z => z).ToArray();
      int len = q.Length + 8;
      return new[] { (byte)(len >> 24), (byte)(len >> 16), (byte)(len >> 8), (byte)len }.Concat(System.Text.Encoding.ASCII.GetBytes(tag)).Concat(q).ToArray();
    };
    Func<int, byte, byte[]> blank = (len, last) => { var q = new byte[len]; q[len - 1] = last; return q; };
    Func<byte, byte[]> init = no => box("ftyp", new[] { new byte[4] }).Concat(box("moov", new[] {
      box("mvhd", new[] { new byte[100] }), box("trak", new[] { box("tkhd", new[] { blank(16, no), new byte[68] }) }),
      box("mvex", new[] { box("trex", new[] { blank(8, no), new byte[16] }) })
    })).ToArray();
    var both = Hls.Join(init(1), init(1));
    Ok("two tracks in one file", both != null && both.Length > init(1).Length && Hls.TrackOf(both) == 1
        && System.Text.Encoding.ASCII.GetString(both).Split(new[] { "trak" }, StringSplitOptions.None).Length == 3);
    Same("damaged sound", Hls.Join(init(1), new byte[] { 0, 0, 0, 99, 1, 2, 3, 4 }), null);
    Same("no way out of the folder", Hls.Plan("#EXT-X-MAP:URI=\"i\"\n#EXTINF:1,\n../../x\n", 9, out h).Count, 0);
    long shift = -1;
    Func<byte, byte[]> piece = v => Box("styp").Concat(Box("moof", Box("traf", Box("tfdt", new byte[] { 0, 0, 0, 0, 0, 0, 1,
        v })))).Concat(Box("mdat", new byte[] { 7, 7 })).ToArray();
    var b1 = Hls.Shift(piece(10), ref shift);
    Same("first time is zero", b1[8 + 8 + 8 + 4 + 3], (byte)0);
    var b2 = Hls.Shift(piece(15), ref shift);
    Same("next follows", b2[31], (byte)5);
    Same("styp is dropped", Encoding.ASCII.GetString(b1, 4, 4), "moof");
    Same("damaged piece", Hls.Shift(new byte[] { 0, 0, 9, 9, 1, 1, 1, 1, 1 }, ref shift), null);
  }
  static void Pages() {
    string s = "{\"5\":{\"success\":true,\"data\":{\"short_description\":\"A &amp; B<br>C\",\"developers\":[\"Dev\"],\"release_date\":{\"date\":\"1 May\"},\"genres\":[{\"description\":\"RPG\"}],\"metacritic\":{\"score\":90},\"screenshots\":[{\"path_full\":\"https://shared.akamai.steamstatic.com/a/ss_1.1920x1080.jpg?t=1\"},{\"path_full\":\"http://evil.com/a.jpg\"}],\"movies\":[{\"name\":\"Trailer\",\"hls_h264\":\"https://video.akamai.steamstatic.com/1/hls_264_master.m3u8?t=1\"},{\"name\":\"Gameplay Video\",\"hls_h264\":\"https://video.akamai.steamstatic.com/2/hls_264_master.m3u8?t=1\"}]}}}";
    var f = Online.ParseFacts(s, "5");
    Same("text", f.About, "A & B\nC");
    Same("only steam pictures", f.Shots.Count, 1);
    Ok("gameplay first", f.Movie.Contains("/2/"));
    Same("score", f.Score, "90");
    Same("no such game", Online.ParseFacts("{\"5\":{\"success\":false}}", "5"), null);
    string find = "{\"items\":[{\"id\":1,\"name\":\"Hades II\"},{\"id\":2,\"name\":\"Hades\"},{\"id\":3,\"name\":\"The Witcher® 3: Wild Hunt - Complete Edition\"}]}";
    Same("exact name", Online.Match(find, "HADES"), "2");
    Same("not similar", Online.Match(find, "Hade"), "");
    Same("edition", Online.Match(find, "The Witcher 3 Wild Hunt"), "3");
    Same("news with headings", Online.Pages("[h2][b]New[/b][/h2][img]{STEAM_CLAN_IMAGE}/1.png[/img][p]Hello there[/p][list][*]one\n[*]two[/list]\n\nend"),
        "# New\nHello there\n• one\n• two\nend");
    Same("an ordinary text", Online.Pages("one\n\ntwo [url=https://x.y]link[/url]"), "one\ntwo link");
    Same("the name of the folder", Online.FullName(new Game { Name = "Hela", Dir = @"D:\Games\Hela of Mice Magic" }), "Hela of Mice Magic");
    Same("another folder", Online.FullName(new Game { Name = "Hela", Dir = @"D:\Games\Stuff" }), "");
    Same("found by it", Online.Match("{\"items\":[{\"id\":3161310,\"name\":\"Hela: of Mice & Magic\"}]}", "Hela of Mice Magic"), "3161310");
    Ok("english for a russian", Tongue.Need("Trading cards are now available", "ru") && !Tongue.Need("Карточки для Steam уже доступны", "ru"));
    Ok("english for a german", Tongue.Need("The new version of the game is here", "de")
        && !Tongue.Need("Die neue Version des Spiels ist da und bringt viele Verbesserungen", "de"));
    Ok("english for an englishman, and numbers", !Tongue.Need("The new version of the game", "en") && !Tongue.Need("1.2.3", "ru"));
    Same("answer of the translator", Tongue.Parse("[[[\"Привет.\\n\",\"Hello.\\n\",null],[\"Мир\",\"World\",null]],null,\"en\"]"), "Привет.\nМир");
    Same("a strange answer", Tongue.Parse("<html>"), "");
    var ev = Online.ParseNews("{\"events\":[{\"gid\":\"5\",\"event_type\":20,\"rtime32_start_time\":1700000300,\"announcement_body\":{\"headline\":\"Sale\",\"body\":\"x\"}},"
        + "{\"gid\":\"6\",\"event_type\":13,\"rtime32_start_time\":1700000100,\"announcement_body\":{\"headline\":\"Patch\",\"body\":\"[h1]Fixes[/h1][list][*]one[/list]\"}},"
        + "{\"gid\":\"../7\",\"event_type\":13,\"rtime32_start_time\":1700000200,\"announcement_body\":{\"headline\":\"Bad\",\"body\":\"\"}}]}", "10", false);
    Same("news of steam", string.Join("|", ev.Select(n => n.Title + "," + n.Url + "," + n.Full + "," + n.Body)),
        "Sale,https://store.steampowered.com/news/app/10/view/5,x,x|Patch,https://store.steampowered.com/news/app/10/view/6,# Fixes\n• one,Fixes • one");
    Same("rest of the translator", string.Join(" ", new[] { 1, 2, 3, 4, 9 }.Select(Tongue.Minutes)), "10 30 90 360 360");
    Same("news text", Online.Clean("[h1]New[/h1] [img]{STEAM_CLAN_IMAGE}/1.png[/img][*]one [url=https://x.y]link[/url]"),
        "New • one link");
    Ok("network is off in tests", Net.Cached("https://example.com", "none", 1) == null);
    Same("steam language", L.Steam, "english");
  }
  static void GameLink() {
    foreach (string f in Directory.GetFiles(Links.Desktop)) File.Delete(f);
    string exe = Exe(@"Half Life\game.exe"), target, args, work;
    var g = new Game { Id = @"xbox:C:\My Games\One\", Store = "xbox", Name = "Half: Life? \"Two\" ★", Exe = exe };
    string foreign = Exe(@"Other\two.exe"), store = Path.Combine(Links.Desktop, "Half Life Two ★.lnk");
    Shortcut.Write(store, foreign, "");
    Ok("none yet", !Links.Has(g));
    Ok("made", Links.Set(g, true) && Links.Has(g));
    Same("the store keeps its own", Shortcut.Target(store), foreign);
    string lnk = Directory.GetFiles(Links.Desktop).Single(f => f != store);
    Same("name", Path.GetFileName(lnk), "Half Life Two ★ (" + AppInfo.Name + ").lnk");
    Shortcut.Read(lnk, out target, out args, out work);
    Same("starts the launcher with this game", target.ToLowerInvariant() + " " + args, Paths.Exe.ToLowerInvariant() + " --play \"xbox:C:\\My Games\\One\\\\\"");
    var twin = new Game { Id = "gog:1", Store = "gog", Name = "Other" };
    Ok("another game has none", !Links.Has(twin));
    // Renamed by hand and the launcher moved: still ours
    string named = Path.Combine(Links.Desktop, "My favourite.lnk"), old = Exe(@"Old place\" + Path.GetFileName(Paths.Exe));
    File.Move(lnk, named);
    Shortcut.Move(named, old);
    Ok("renamed", Links.Has(g));
    Links.Refresh();
    Same("both copies are there", Shortcut.Target(named), old);
    File.Delete(old);
    Links.Refresh();
    Same("corrected", Shortcut.Target(named).ToLowerInvariant() + " " + Shortcut.Args(named), Paths.Exe.ToLowerInvariant() + " " + args);
    Paths.Given = true;
    Ok("another folder with settings is another shortcut", !Links.Has(g) && Links.Set(twin, true) && Links.Has(twin));
    Ok("and it is named", Directory.GetFiles(Links.Desktop).Any(f => Shortcut.Args(f) == "--data " + Paths.Quote(Paths.Data) + " --play \"gog:1\""));
    Links.Set(twin, false);
    Paths.Given = false;
    Ok("taken away, the others stay", Links.Set(g, false) && !Links.Has(g) && Directory.GetFiles(Links.Desktop).Length == 1);
    File.Delete(store);
    foreach (string n in new[] { "???", "", "...", new string('x', 300) }) {
      var x = new Game { Id = "gog:n" + n.Length, Store = "gog", Name = n };
      Ok("a strange name", Links.Set(x, true) && Links.Has(x) && Links.Set(x, false) && Directory.GetFiles(Links.Desktop).Length == 0);
    }
    // The second start and the first one
    Ok("nothing is asked for", Order.Take() == null);
    Order.Put("steam:10");
    Same("asked", Order.Take(), "steam:10");
    Ok("once", Order.Take() == null);
    Order.Put("steam:10");
    File.SetLastWriteTimeUtc(Paths.In("play.txt"), DateTime.UtcNow.AddMinutes(-2));
    Ok("an old note starts nothing", Order.Take() == null && !File.Exists(Paths.In("play.txt")));
  }
  static void TwoSources() {
    var r = new PadReader();
    var t = new DateTime(2026, 1, 1);
    var a = new PadState { B = Btn.South };
    var none = new PadState();
    Func<int, DateTime> at = ms => t.AddMilliseconds(ms);
    Ok("a button that was held before does not count", !r.Echo(a, at(0), .35f));
    r.Feed(none, at(10), false, .35f);
    Ok("nothing is pressed: the keyboard works", !r.Echo(none, at(20), .35f));
    Ok("the key comes first, the pad is already pressed", r.Echo(a, at(1000), .35f));
    Same("and its own press still counts", string.Join(",", r.Feed(a, at(1010), false, .35f)), "Ok");
    Ok("the key comes second", r.Echo(a, at(1030), .35f));
    r.Feed(none, at(1100), false, .35f);
    Ok("the key goes up a moment later", r.Echo(none, at(1140), .35f));
    Ok("then the keyboard is free", !r.Echo(none, at(1300), .35f));
    Ok("a stick too", r.Echo(new PadState { LY = 1 }, at(2000), .35f) && !r.Echo(none, at(2400), .35f));
    Ok("a stuck switch", r.Echo(a, at(3000), .35f) && r.Echo(a, at(12000), .35f) && !r.Echo(a, at(13500), .35f) && !r.Echo(a, at(60000), .35f)
        && !r.Echo(none, at(60050), .35f));
  }
  static void Search() {
    var l = new[] {
      "Red Dead Redemption 2", "The Witcher 3: Wild Hunt", "Grand Theft Auto V", "Pokémon Snap", "Ведьмак", "Dawn of War", "Half-Life 2",
      "Baldur's Gate 3", "Hades", "Hades II", "Shadow of Mordor", "Ёлка"
    }.Select(x => new Game { Id = "s:" + x, Name = x }).ToList();
    Func<string, string> ask = q => string.Join("|", Find.In(l, q).Select(g => g.Title));
    foreach (var x in new[] {
      "rdr2=Red Dead Redemption 2", "tw3=The Witcher 3: Wild Hunt", "witcher=The Witcher 3: Wild Hunt", "цшесрук=The Witcher 3: Wild Hunt",
      "gta 5=Grand Theft Auto V", "gta v=Grand Theft Auto V", "gta=Grand Theft Auto V", "pokemon=Pokémon Snap", "ведьмак=Ведьмак",
      "dtlmvfr=Ведьмак", "dow=Dawn of War|Shadow of Mordor", "half life=Half-Life 2", "HALFLIFE2=Half-Life 2", "baldurs=Baldur's Gate 3", "hades=Hades|Hades II",
      "hades 2=Hades II", "hunt wild=The Witcher 3: Wild Hunt", "wicher=The Witcher 3: Wild Hunt", "redemtion=Red Dead Redemption 2",
      "елка=Ёлка", "zzz=", "mordor=Shadow of Mordor", "qqqqqqqq="
    }) Same("search " + x.Split('=')[0], ask(x.Split('=')[0]), x.Split('=')[1]);
    Same("an empty question", Find.In(l, " ").Count, l.Count);
    Same("only signs", Find.In(l, "!?").Count, l.Count);
    Same("there and back", Find.Swap(Find.Swap("witcher")), "witcher");
    Ok("strange names", Find.In(new[] { "", "???", "東方", "İstanbul" }.Select(x => new Game { Name = x }).ToList(), "東").Count == 1);
  }
  static void StorePictures() {
    foreach (string u in new[] {
      "https://cdn1.epicgames.com/item/a/Tall_1200x1600-0f.jpg?h=900&resize=1&w=675", "https://images.gog-statics.com/ab.jpg",
      "https://store-images.s-microsoft.com/image/apps.1.2.3-4?h=900&format=jpg", "https://img.itch.zone/aW1h/315x250%23c/a%3D.png"
    }) Ok("a store: " + u, StoreArt.Good(u));
    foreach (string u in new[] {
      "http://cdn1.epicgames.com/a.jpg", "https://epicgames.com.evil.org/a.jpg", "https://evil.org/epicgames.com/a.jpg", "", null,
      "https://evilgog.com/a.jpg", "https://a@gog.com/a.jpg", "https://cdn1.epicgames.com/../a.jpg", "file:///C:/a.jpg"
    }) Ok("not a store: " + u, !StoreArt.Good(u));

    // Epic: base64 around JSON
    string item = new string('a', 32), cat = Convert.ToBase64String(Encoding.UTF8.GetBytes("[{\"id\":\"" + item + "\",\"title\":\"Quail\","
        + "\"description\":\"Quail\",\"developer\":\"Dev\",\"keyImages\":[{\"type\":\"DieselGameBox\",\"url\":\"https://cdn1.epicgames.com/w.jpg\"},"
        + "{\"type\":\"DieselGameBoxTall\",\"url\":\"https://cdn1.epicgames.com/t.jpg\"},{\"type\":\"OfferImageTall\",\"url\":\"http://evil.org/t.jpg\"}]},"
        + "{\"id\":\"b\",\"title\":\"No pictures\",\"description\":\"A long and quiet game about nothing at all.\"}]"));
    var c = StoreArt.Catalog(cat);
    Same("epic", string.Join("|", c[item].Covers.Concat(c[item].Wide)) + c[item].Facts.About + c[item].Facts.Developer,
        "https://cdn1.epicgames.com/t.jpg?h=900&resize=1&w=675|https://cdn1.epicgames.com/w.jpg?h=1080&resize=1&w=1920Dev");
    Same("epic, only words", c["b"].Covers.Count + c["b"].Facts.About, "0A long and quiet game about nothing at all.");
    Put(@"ProgramData\Epic\EpicGamesLauncher\Data\Catalog\catcache.bin", cat);
    var g = new Game { Id = "epic:Quail", Store = "epic", Name = "Quail", Uri = "com.epicgames.launcher://apps/ns%3A" + item + "%3AQuail?action=launch" };
    Same("found by the number", StoreArt.Of(g).Covers.Count, 1);
    g.Uri = "com.epicgames.launcher://apps/Quail?action=launch";
    Ok("no number", StoreArt.Of(g) == null);
    Put(@"ProgramData\Epic\EpicGamesLauncher\Data\Catalog\catcache.bin", "broken!");
    g.Uri = "com.epicgames.launcher://apps/ns%3A" + item + "%3AQuail?action=launch";
    Ok("a broken file", StoreArt.Of(g) == null);
    File.Delete(In(@"ProgramData\Epic\EpicGamesLauncher\Data\Catalog\catcache.bin"));

    string hash = new string('0', 64);
    var s = StoreArt.GogPage("{\"_links\":{\"boxArtImage\":{\"href\":\"https://images.gog-statics.com/" + hash + ".jpg\"},\"backgroundImage\":{\"href\":\"https://images.gog-statics.com/b.jpg\"}},"
        + "\"_embedded\":{\"product\":{\"globalReleaseDate\":\"2007-10-26T00:00:00+02:00\"},\"developers\":[{\"name\":\"D1\"},{\"name\":\"D2\"}],\"tags\":[{\"name\":\"RPG\"}],"
        + "\"screenshots\":[{\"_links\":{\"self\":{\"href\":\"https://images.gog-statics.com/c_{formatter}.jpg\"}}}]}}");
    Same("gog", string.Join("|", s.Covers.Concat(s.Wide).Concat(s.Facts.Shots)).Replace(hash, "#").Replace("https://images.gog-statics.com/", ""),
        "#_glx_vertical_cover.jpg|#.jpg|b.jpg|c_1600.jpg");
    Same("gog, words", s.Facts.Developer + "|" + s.Facts.Genres + "|" + s.Facts.Released.Contains("2007"), "D1, D2|RPG|True");
    Ok("small picture", StoreArt.Small(s.Facts.Shots[0]).EndsWith("c_product_card_screenshot_748.jpg"));
    Ok("an empty page", StoreArt.GogPage("{}").Covers.Count == 0 && StoreArt.GogPage("{\"message\":\"not found\"}").Facts.Shots.Count == 0);

    s = StoreArt.XboxPage("{\"Products\":[{\"LocalizedProperties\":[{\"DeveloperName\":\"\",\"PublisherName\":\"Pub\",\"ProductTitle\":\"T\",\"ShortDescription\":\"\",\"ProductDescription\":\"Build\\r\\nand explore a very large world.\","
        + "\"Images\":[{\"ImagePurpose\":\"BoxArt\",\"Uri\":\"//store-images.s-microsoft.com/b\"},{\"ImagePurpose\":\"Poster\",\"Uri\":\"//store-images.s-microsoft.com/p\"},{\"ImagePurpose\":\"Screenshot\",\"Uri\":\"//evil.org/s\"}]}],"
        + "\"MarketProperties\":[{\"OriginalReleaseDate\":\"1753-01-01T00:00:00Z\"}]}]}");
    Same("xbox", string.Join("|", s.Covers) + "|" + s.Facts.About + "|" + s.Facts.Developer + "|" + s.Facts.Released + "|" + s.Facts.Shots.Count,
        "https://store-images.s-microsoft.com/p?h=900&format=jpg|https://store-images.s-microsoft.com/b?h=900&format=jpg|Build and explore a very large world.|Pub||0");
    Ok("xbox does not know it", StoreArt.XboxPage("{\"Products\":[]}") == null);

    Put(@"AppData\heroic\store_cache\legendary_library.json", "{\"library\":[{\"app_name\":\"Q\",\"title\":\"Q\",\"art_cover\":\"https://cdn1.epicgames.com/w.jpg\",\"art_square\":\"https://cdn1.epicgames.com/t.jpg\",\"extra\":{\"about\":{\"description\":\"\"}}}]}");
    s = StoreArt.Of(new Game { Id = "heroic:legendary:Q", Store = "heroic", Name = "Q" });
    Same("heroic", s.Covers[0] + s.Wide[0], "https://cdn1.epicgames.com/t.jpghttps://cdn1.epicgames.com/w.jpg");
    Ok("others", StoreArt.Of(new Game { Id = "folder:x", Store = "folder", Name = "Q" }) == null
        && StoreArt.Of(new Game { Id = "itch:987654", Store = "itch", Name = "Q" }) == null
        && StoreArt.Of(new Game { Id = "amazon:5", Store = "amazon", Name = "Q" }) == null
        && StoreArt.Of(new Game { Id = "heroic:gog:../x", Store = "heroic", Name = "Q" }) == null);

    Same("short text stays", StoreArt.Short("One.\n Two."), "One. Two.");
    string many = string.Join(" ", Enumerable.Repeat("A sentence of five words.", 40));
    Ok("whole sentences", StoreArt.Short(many).Length <= 330 && StoreArt.Short(many).EndsWith("words."));
    Ok("no sentences", StoreArt.Short(string.Join(" ", Enumerable.Repeat("word", 200))).EndsWith("word…"));
    Ok("one long word", StoreArt.Short(new string('x', 900)).Length == 331);

    // The picture lies on disk: shown without the internet, and Steam's own is better when there is one
    var q = new Game { Id = "gog:77", Store = "gog", Name = "Seventy Seven" };
    Ok("nothing yet", Online.Local(q, "cover") == null);
    string f = Path.Combine(Paths.Cache, "art", "own_" + Paths.Safe(q.Id) + "_cover.jpg");
    Directory.CreateDirectory(Path.GetDirectoryName(f));
    File.WriteAllBytes(f, new byte[] { 1 });
    Same("from the store", Online.Local(q, "cover"), f);
    q.SteamId = "77";
    string steam = Path.Combine(Paths.Cache, "art", "77_cover.jpg");
    File.WriteAllBytes(steam, new byte[] { 1 });
    Same("from Steam", Online.Local(q, "cover"), steam);
    File.Delete(f);
    File.Delete(steam);

    string me = Path.Combine(Environment.SystemDirectory, "notepad.exe");
    if (File.Exists(me)) Ok("a large icon", Pictures.BigIcon(me) != null && Pictures.BigIcon(me).PixelWidth == 256);
    Ok("no icon", Pictures.BigIcon(In("none.exe")) == null && Pictures.BigIcon(Exe(@"NoIcon\a.exe")) == null);
  }
  static void Headset() {
    var l = Battery.ParseTool("{\"devices\":[{\"device\":\"Headset A\",\"battery\":{\"status\":\"BATTERY_AVAILABLE\",\"level\":64}},{\"device\":\"B\",\"battery\":{\"status\":\"BATTERY_UNAVAILABLE\",\"level\":-1}},{\"device\":\"C\"}]}");
    Same("headset", string.Join("|", l.Select(c => c.Name + c.Level)), "Headset A64");
    Battery.Bluetooth();
    var o = new List<Output> { new Output { Id = "a" }, new Output { Id = "b" }, new Output { Id = "c" } };
    Same("next output", Audio.Next(o, "b", new List<string>()).Id, "c");
    Same("round", Audio.Next(o, "c", new List<string>()).Id, "a");
    Same("favourites", Audio.Next(o, "a", new List<string> { "a", "c" }).Id, "c");
    Ok("click sound", Audio.Note(500, 50, .05).Length > 1000);
  }
  static byte[] Node(byte type, string key, params byte[][] body) {
    return new[] { type }.Concat(Encoding.UTF8.GetBytes(key)).Concat(new byte[] { 0 }).Concat(body.SelectMany(x => x))
        .Concat(type == 0 ? new byte[] { 8 } : new byte[0]).ToArray();
  }
  static byte[] Word(string s) { return Encoding.UTF8.GetBytes(s).Concat(new byte[] { 0 }).ToArray(); }
  static void Extras() {
    Func<string, string, string, byte[]> feat = (bit, api, hidden) => Node(0, bit, Node(1, "name", Word(api)),
        Node(0, "display", Node(0, "name", Node(1, "english", Word("Name " + api))), Node(1, "desc", Word("About " + api)),
        Node(1, "hidden", Word(hidden)), Node(1, "icon", Word("a.jpg"))));
    byte[] schema = Node(0, "20", Node(0, "stats", Node(0, "1", Node(0, "bits", feat("0", "A", "0"), feat("1", "B", "1"),
        feat("2", "C", "0"))))), mine = Node(0, "cache", Node(0, "1", Node(2, "data", BitConverter.GetBytes(5u)),
        Node(0, "AchievementTimes", Node(2, "0", BitConverter.GetBytes(1700000000u)),
        Node(2, "2", BitConverter.GetBytes(1700009999u)))));
    var l = Feats.Sort(Feats.Merge(Bin.Read(schema), Bin.Read(mine)));
    Same("achievements, newest first", string.Join("|", l.Select(f => f.Name + f.Done)), "Name CTrue|Name ATrue|Name BFalse");
    Ok("hidden one", l[2].Secret && !l[0].Secret && l[0].About == "About C");
    Same("without a player file", Feats.Merge(Bin.Read(schema), null).Count(f => f.Done), 0);
    bool threw = false;
    try { Bin.Read(new byte[] { 0, 65, 66 }); } catch (InvalidDataException) { threw = true; }
    Ok("a damaged file is noticed", threw);
    string dir = In("Steam", "appcache", "stats");
    Directory.CreateDirectory(dir);
    File.WriteAllBytes(Path.Combine(dir, "UserGameStatsSchema_20.bin"), schema);
    File.WriteAllBytes(Path.Combine(dir, "UserGameStats_7_20.bin"), mine);
    var g = new Game { Id = "steam:20", Store = "steam", SteamId = "20" };
    Same("read from Steam's folder", Feats.Of(g).Count, 3);
    File.WriteAllBytes(Path.Combine(dir, "UserGameStatsSchema_20.bin"), new byte[] { 0, 1, 2 });
    Same("damaged on disk", Feats.Of(g), null);
    File.WriteAllBytes(Path.Combine(dir, "UserGameStatsSchema_20.bin"), schema);
    Func<string, string, string, Load> acf = (flags, all,
        got) => Loads.Parse("\"AppState\" { \"appid\" \"5\" \"name\" \"N\" \"StateFlags\" \"" + flags
        + "\" \"BytesToDownload\" \"" + all + "\" \"BytesDownloaded\" \"" + got + "\" }");
    Same("installed", acf("4", "100", "100"), null);
    Same("downloading", acf("1026", "200", "50").Percent, 25);
    Ok("not paused", !acf("1026", "200", "50").Paused);
    Ok("paused", acf("514", "200", "50").Paused);
    Same("finished pieces", acf("1026", "200", "200"), null);
    Same("not a manifest", Loads.Parse("x"), null);
    Exe(@"Size\a.bin", 300);
    Exe(@"Size\sub\b.bin", 700);
    Same("folder size", Disk.Count(In("Size"), () => false), 1000L * 1024);
    Same("a store knows better", Disk.Of(new Game { Size = 77, Dir = In("Size") }, () => false), 77L);
    Same("no folder", Disk.Of(new Game { Dir = In("nowhere") }, () => false), -1L);
    Same("room for a game", Room.Parse("{\"minimum\":\"<strong>Storage:<\\/strong> 60 GB available space<br>\",\"recommended\":\"\\u003Cstrong\\u003EStorage:\\u003C/strong\\u003E 75,5 GB\"}"),
        (long)(75.5 * (1L << 30)));
    Same("old words for it", Room.Parse("<strong>Hard Drive:<\\/strong> 700 MB HD space"), 700L << 20);
    Same("nothing about room", Room.Parse("{\"minimum\":\"Memory: 16 GB RAM\"}") + Room.Parse(null), 0L);
    Ok("too little room", Room.Tell(80L << 30, 20L << 30, "D:") == L.T("room.little", "80 GB", "D:", "20 GB")
        && Room.Tell(8L << 30, 20L << 30, "D:") == L.T("room.enough", "8 GB", "D:", "20 GB")
        && Room.Tell(0, 20L << 30, "D:") == L.T("room.free", "D:", "20 GB") && Room.Tell(5, -1, "") == "");
    Same("name of an addon", string.Join("|", new[] { "Crusader Kings III: Royal Court", "Crusader Kings® III - Wards", "Royal Court", "Crusader Kings IIIa" }
        .Select(x => Addons.Short("Crusader Kings III", x))), "Royal Court|Wards|Royal Court|Crusader Kings IIIa");
    var dlc = Addons.Parse("{\"name\":\"G\",\"dlc\":[{\"id\":5,\"name\":\"G: One\",\"header_image\":\"https://evil.example/a.jpg\",\"release_date\":{\"steam\":\"70\"}},"
        + "{\"id\":6,\"name\":\"Two\",\"release_date\":{\"steam\":\"90\"}},{\"id\":6,\"name\":\"Twice\"},{\"id\":\"../7\",\"name\":\"Bad\"},{\"id\":8,\"name\":\"Three\"}]}");
    Same("addons", string.Join("|", dlc.Select(x => x.Id + x.Name + x.Picture + x.Date)), "5One70|6Two90|8Three0");
    var bought = Addons.Have("\"5\" { \"manifest\" \"1\" \"dlcappid\" \"6\" }");
    Same("order of addons", string.Join("", Addons.Sort(dlc, bought, x => x.Id == "8" ? 50 : 0).Select(x => x.Id)), "856");
    Ok("no addons", Addons.Parse("{\"status\":1,\"dlc\":[]}").Count == 0 && Addons.Parse("x").Count == 0 && Addons.Have(null).Count == 0);
    var mk = Online.ParseMark("{\"query_summary\":{\"review_score_desc\":\"Very Positive\",\"total_positive\":969,\"total_reviews\":1000}}");
    Ok("the mark", mk.Word == "Very Positive" && mk.Percent == 96 && mk.Count == 1000);
    Ok("too few reviews", Online.ParseMark("{\"query_summary\":{\"review_score_desc\":\"3 user reviews\",\"total_positive\":3,\"total_reviews\":3}}") == null
        && Online.ParseMark("{}") == null);
    var kept = Online.ReadMark("96|1000|Very Positive");
    Ok("the mark was kept", kept.Percent == 96 && kept.Count == 1000 && kept.Word == "Very Positive" && Online.ReadMark("") == null
        && Online.ReadMark(null) == null && Online.ReadMark("a|b|c") == null);
    long today = 100L * 365 * 86400;
    Func<string, long, long, bool> stale = (store, last, added) => Disk.Stale(new Game { Id = "s", Store = store, Last = last, Added = added }, today);
    Ok("long not played", stale("steam", today - 61 * 86400, 0) && stale("folder", today - 61 * 86400, 0));
    Ok("played lately", !stale("steam", today - 59 * 86400, 0) && !stale("steam", 0, today - 5 * 86400));
    Ok("never started", stale("steam", 0, 0) && !stale("folder", 0, 0));
    Exe(@"Fresh\a.bin", 1);
    Ok("installed today", !Disk.Stale(new Game { Store = "steam", Dir = In("Fresh"), Last = 5 }, Library.Unix(DateTime.UtcNow)));
    Func<int, long[]> played = k => new long[] { k * 10, 1000 };
    long later = 1000 + 15 * 86400;
    Same("usual time", Online.Middle(Enumerable.Range(1, 21).Select(played), later), 110);
    Same("still playing", Online.Middle(Enumerable.Range(1, 21).Select(played), 2000), 0);
    Same("too few of them", Online.Middle(Enumerable.Range(1, 19).Select(played), later), 0);
    var level = new byte[12]; level[0] = 4;
    var mute = new byte[12]; mute[0] = 11;
    Ok("level zero is silence", Ready.Silent(level, null));
    BitConverter.GetBytes(.7f).CopyTo(level, 8);
    Ok("the sound is on", !Ready.Silent(level, mute) && !Ready.Silent(null, null));
    mute[8] = mute[9] = 255;
    Ok("muted", Ready.Silent(level, mute));
    const string rec = @"{2}.\\?\usb#vid_1&pid_2#7&abc#{6994ad04-93ef-11d0}\x|\Device\HarddiskVolume12\Games\One\bin\a.exe%b{0}";
    string dev = Ready.Bare(@"{2}.\\?\USB#VID_1&PID_2#9&zzz#{6994AD04}");
    Ok("the record of a game", Ready.About(rec, dev, @"D:\Games\One") && Ready.About(rec, dev, @"D:\games\one\"));
    Ok("records of others", !Ready.About(rec, dev, @"D:\Games\On") && !Ready.About(rec, "other", @"D:\Games\One") && !Ready.About("#", dev, @"D:\Games\One")
        && !Ready.About(null, dev, @"D:\Games\One"));
    var often = new Game { IsApp = true };
    Library.Count(often, 1000);
    Library.Count(often, 1000);
    Ok("started twice", Library.Often(often, 1000) == 2000 && Math.Abs(Library.Often(often, 1000 + 30 * 86400) - 1000) < 1);
    Same("never started", Library.Often(new Game(), 5), 0.0);
    Same("in megabytes", Disk.Say(5L << 20), "5 MB");
    Same("in gigabytes", Disk.Say(3L << 29), "1.5 GB");
    string offer = "{\"promotionalOffers\":[{\"startDate\":\"2026-01-01T00:00:00Z\",\"endDate\":\"2026-02-01T00:00:00Z\",\"discountSetting\":{\"discountPercentage\":OFF}}]}", epic = "{\"data\":{\"Catalog\":{\"searchStore\":{\"elements\":[" + string.Join(",", new[] { "0", "50" }.Select((off, k) => "{\"id\":\"" + k + "\",\"title\":\"G" + k + "\",\"productSlug\":\"g-one/home\",\"promotions\":{\"promotionalOffers\":[" + offer.Replace("OFF", off) + "]}}")) + ",{\"id\":\"z\",\"title\":\"Z\",\"promotions\":null}]}}}}";
    var free = Gifts.Epic(epic, new DateTime(2026, 1, 10));
    Same("epic gives away", string.Join("|", free.Select(x => x.Name + " " + x.Url)), "G0 https://store.epicgames.com/p/g-one");
    Same("too late", Gifts.Epic(epic, new DateTime(2026, 3, 1)).Count, 0);
    Same("strange answer", Gifts.Epic("{}", DateTime.Now).Count, 0);
    string row = "<a href=\"x\" data-ds-appid=\"{0}\"><span class=\"title\">T &amp; {0}</span><div data-price-final=\"{1}\" data-discount=\"{2}\"></div></a>";
    free = Gifts.Steam(J.Text(new Dictionary<string, object> { {
      "results_html", string.Format(row, 1, 0, 100) + string.Format(row, 2, 0, 0) + string.Format(row, 3, 500, 50)
    } }));
    Same("steam gives away", string.Join("|", free.Select(x => x.Name + x.Url)), "T & 1https://store.steampowered.com/app/1");
    Settings.Set("gifts", false); Same("free games are off at first", Gifts.Now().Count, 0);
  }
  static byte[] Join(params object[] l) {
    var m = new MemoryStream();
    foreach (object o in l) {
      byte[] b = o is string ? Encoding.UTF8.GetBytes((string)o + "\0") : o is uint ? BitConverter.GetBytes((uint)o)
          : new[] { (byte)(int)o };
      m.Write(b, 0, b.Length);
    }
    return m.ToArray();
  }
  static void SteamByHand() {
    Func<string, uint, string, string, uint, byte[]> one = (n, id, name, exe, hidden) => Join(0, n, 2, "appid", id, 1, "AppName",
        name,
        1, "Exe", "\"" + exe + "\"", 1, "StartDir", "\"" + Path.GetDirectoryName(exe) + "\\\"", 2, "IsHidden", hidden,
        2, "LastPlayTime", 1700000000u, 0, "tags", 8, 8);
    string hand = Exe(@"Hand\Hand.exe");
    byte[] all = Join(0, "shortcuts").Concat(one("0", 3000000001u, "Hand Game", hand, 0))
        .Concat(one("1", 3000000002u, "Hidden One", @"D:\Hid\h.exe", 1)).Concat(one("2", 3000000003u, "This Launcher", Paths.Exe,
            0))
        .Concat(one("3", 3000000004u, "On Desktop", Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.DesktopDirectory), "x.exe"), 0)).Concat(Join(8, 8)).ToArray();
    var l = SteamOwnStore.Read(all);
    Same("two of four", string.Join("|", l.Select(g => g.Name)), "Hand Game|On Desktop");
    Same("address", l[0].Uri, "steam://rungameid/" + (3000000001ul * 4294967296ul + 0x02000000ul));
    Ok("address is allowed", Runner.GoodUri(l[0].Uri));
    Same("folder", l[0].Dir, In("Hand"));
    Same("a shared folder does not belong to a game", l[1].Dir, "");
    Same("last start", l[0].StoreLast, 1700000000L);
    Same("empty file", SteamOwnStore.Read(Join(0, "shortcuts", 8, 8)).Count, 0);
    // pictures chosen in Steam
    Put(@"Steam\userdata\77\config\grid\3000000001p.png", "x");
    Put(@"Steam\userdata\77\config\grid\20_hero.jpg", "x");
    SteamStore.Forget();
    Ok("cover from Steam", (Online.Local(l[0], "cover") ?? "").EndsWith("3000000001p.png"));
    Ok("wide picture from Steam", (Online.Local(new Game { Id = "steam:20", Store = "steam", SteamId = "20" }, "hero") ?? "")
        .EndsWith("20_hero.jpg"));
    // the player's own screenshots
    Put(@"Videos\Captures\Hand Game 2026-01-31 20-15-10.png", "x");
    Put(@"Videos\Captures\Hand Game 1_2_2026 8_15_10 PM.png", "x");
    Put(@"Videos\Captures\Other Game 2026-01-31 20-15-10.png", "x");
    Put(@"Videos\Hand Game\Screenshot 1.png", "x");
    Same("own screenshots", GamePage.OwnShots(l[0], In("Videos")).Count, 3);
  }
  static void Later() {
    var noon = new DateTime(2026, 3, 10, 12, 0, 0);
    Played.Forget();
    Played.Add("a", noon, noon.AddMinutes(30));
    Played.Add("a", noon.AddHours(11.5), noon.AddHours(12.5));      // over midnight
    Played.Add("b", noon.AddDays(-9), noon.AddDays(-9).AddMinutes(5));
    Played.Add("b", noon, noon.AddMinutes(-5));
    Played.Forget();      // read again from the disk
    Same("a day", Played.Last(1, noon)["a"], 3600L);
    Same("over midnight", Played.Last(1, noon.AddDays(1))["a"], 1800L);
    Same("a week", Played.Last(7, noon.AddDays(1)).Count, 1);
    Same("a month", Played.Last(30, noon)["b"], 300L);
    Played.Add("c", noon.AddDays(500), noon.AddDays(500).AddMinutes(1));
    Same("old days are dropped", Played.Last(900, noon.AddDays(500)).Count, 1);
    File.Delete(Paths.In("played.json"));
    Played.Forget();
    Func<int, int, double> dark = (from, h) => Win.Dark(30, from, noon.Date.AddHours(h));
    Ok("evening", dark(22, 22) == .3 && dark(22, 23) == .3 && dark(22, 3) == .3 && dark(22, 7) == 0 && dark(22, 21) == 0);
    Ok("from midnight", dark(0, 0) == .3 && dark(0, 6) == .3 && dark(0, 7) == 0 && dark(0, 23) == 0);
    Ok("never black", Win.Dark(100, 22, noon.Date) == .6 && Win.Dark(0, 22, noon.Date) == 0);
    Ok("versions", Updates.Newer("v0.2.0", "0.1.0") && Updates.Newer("1.10", "1.9.5") && !Updates.Newer("v0.1.0", "0.1.0")
        && !Updates.Newer("nightly", "0.1.0") && !Updates.Newer("", "0.1.0") && !Updates.Newer("0.0.9", "0.1.0"));
    Same("release", Updates.Read("{\"tag_name\":\"v0.3.0\",\"draft\":false}", "0.1.0").Tag, "v0.3.0");
    Same("not finished", Updates.Read("{\"tag_name\":\"v0.3.0\",\"prerelease\":true}", "0.1.0"), null);
    Same("not a release", Updates.Read("{\"message\":\"Not Found\"}", "0.1.0"), null);
    string home = AppInfo.Repo; AppInfo.Repo = "";
    Ok("no address, no questions", !Updates.Can && Updates.Find() == null);
    AppInfo.Repo = home;
    AfterLoads.Set(null, "");
    int n = 0;
    while (n < 50 && !AfterLoads.Step(0, false)) n++;
    Same("nothing was downloaded", n, 50);
    AfterLoads.Step(2, false);
    for (n = 1; n < 50 && !AfterLoads.Step(0, false); n++) { }
    Same("quiet for three minutes", n, 6);
    AfterLoads.Set(null, "");
    AfterLoads.Step(1, false);
    for (n = 0; n < 5; n++) AfterLoads.Step(0, false);
    Ok("the next game starts", !AfterLoads.Step(1, false) && !AfterLoads.Step(0, false));
    for (n = 0; n < 20; n++) if (AfterLoads.Step(0, true)) break;
    Same("somebody plays", n, 20);
    AfterLoads.Set(null, "");
    Func<int, bool> busy = f => Loads.Working("\"AppState\" { \"appid\" \"5\" \"StateFlags\" \"" + f + "\" }");
    Ok("unpacking", busy(1026 | 2097152) && busy(4 | 131072) && busy(256 | 2) && !busy(4) && !busy(1026) && !busy(512 | 1048576));
  }
  // The same kinds of files that Steam writes, with invented games
  static byte[] Data(string id, string name, string type, string[] words) {
    Func<string, byte[]> key = k => words == null ? Encoding.UTF8.GetBytes(k + "\0")
        : BitConverter.GetBytes(Array.IndexOf(words, k));
    var m = new List<byte>();
    m.Add(0); m.AddRange(key("appinfo"));
    m.Add(2); m.AddRange(key("appid")); m.AddRange(BitConverter.GetBytes(uint.Parse(id)));
    m.Add(0); m.AddRange(key("common"));
    m.Add(1); m.AddRange(key("name")); m.AddRange(Encoding.UTF8.GetBytes(name + "\0"));
    m.Add(1); m.AddRange(key("type")); m.AddRange(Encoding.UTF8.GetBytes(type + "\0"));
    m.AddRange(new byte[] { 8, 8, 8 });
    return m.ToArray();
  }
  static void NotInstalled() {
    string[] words = { "appinfo", "appid", "common", "name", "type" };
    var games = new[] { new[] { "70", "Old Friend", "game" }, new[] { "80", "Big Tool", "Tool" }, new[] { "90", "Пёс", "Game" },
        new[] { "95", "Never Played", "game" } };
    byte[] text = Encoding.UTF8.GetBytes(string.Join("\0", words) + "\0");
    // the new kind: many small files
    var data = games.Select(g => new byte[20].Concat(Data(g[0], g[1], g[2], words)).ToArray()).ToList();
    var b = new List<byte>();
    foreach (int x in new[] { 0x0756442A, 1, 0, 256, games.Length, 80, words.Length, text.Length, data.Sum(d => d.Length), 0, 0 })
      b.AddRange(BitConverter.GetBytes(x));
    int at = 0;
    for (int k = 0; k < games.Length; k++) {
      foreach (int x in new[] { int.Parse(games[k][0]), at, data[k].Length }) b.AddRange(BitConverter.GetBytes(x));
      b.AddRange(new byte[68]);
      at += data[k].Length;
    }
    b.AddRange(text);
    foreach (var d in data) b.AddRange(d);
    Directory.CreateDirectory(In(@"Away\new\appinfo"));
    File.WriteAllBytes(In(@"Away\new\appinfo\appinfo_00.vdf"), b.ToArray());
    File.WriteAllBytes(In(@"Away\new\appinfo\appinfo_01.vdf"), b.Take(16).Concat(new byte[28]).ToArray());
    var want = new HashSet<string> { "70", "80", "90" };
    Action<string> check = dir => {
      var r = SteamInfo.Read(In(dir), want);
      Same(dir, string.Join("|", r.OrderBy(x => x.Key).Select(x => x.Key + x.Value[0] + x.Value[1])),
          "70Old Friendgame|80Big Tooltool|90Пёсgame");
    };
    check(@"Away\new");
    // the older kinds: one big file
    foreach (int v in new[] { 7, 8, 9 }) {
      b.Clear();
      b.AddRange(BitConverter.GetBytes(0x07564420 + v));
      b.AddRange(BitConverter.GetBytes(1));
      if (v == 9) b.AddRange(new byte[8]);
      foreach (var g in games) {
        var d = Data(g[0], g[1], g[2], v == 9 ? words : null);
        b.AddRange(BitConverter.GetBytes(int.Parse(g[0])));
        b.AddRange(BitConverter.GetBytes(d.Length + (v == 7 ? 40 : 60)));
        b.AddRange(new byte[v == 7 ? 40 : 60]);
        b.AddRange(d);
      }
      b.AddRange(new byte[4]);
      var all = b.ToArray();
      if (v == 9) {
        BitConverter.GetBytes((long)all.Length).CopyTo(all, 8);
        all = all.Concat(BitConverter.GetBytes(words.Length)).Concat(text).ToArray();
      }
      Directory.CreateDirectory(In(@"Away\" + v));
      File.WriteAllBytes(In(@"Away\" + v + @"\appinfo.vdf"), all);
      check(@"Away\" + v);
      File.WriteAllBytes(In(@"Away\" + v + @"\appinfo.vdf"), all.Take(all.Length / 2).ToArray());
      Ok("cut off " + v, SteamInfo.Read(In(@"Away\" + v), want).Count < 4);
    }
    Same("nothing there", SteamInfo.Read(In(@"Away\none"), want).Count, 0);
    // the whole way: played, not installed, a game and not a tool
    File.WriteAllText(In(@"Away\new\x"), "");
    Directory.CreateDirectory(In(@"AwaySteam\appcache\appinfo"));
    File.Copy(In(@"Away\new\appinfo\appinfo_00.vdf"), In(@"AwaySteam\appcache\appinfo\appinfo_00.vdf"), true);
    Put(@"AwaySteam\steamapps\appmanifest_90.acf", "\"AppState\" { \"appid\" \"90\" }");
    Put(@"AwaySteam\userdata\1\config\localconfig.vdf",
        "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"apps\" {"
        + " \"70\" { \"LastPlayed\" \"1700000000\" \"Playtime\" \"90\" } \"80\" { \"Playtime\" \"5\" } \"90\" { \"Playtime\" \"7\" }"
        + " \"95\" { \"Playtime\" \"0\" } } } } } }");
    var l = Away.Find(In("AwaySteam"));
    Same("only one is left", string.Join("|", l.Select(g => g.Name + g.Uri + g.StoreSeconds)),
        "Old Friendsteam://install/705400");
  }
  static BitmapSource Plain(params Color[] c) {
    var p = new byte[60 * 90 * 4];
    for (int y = 0; y < 90; y++)
      for (int x = 0; x < 60; x++) {
        var one = c[x * c.Length / 60];
        int i = (y * 60 + x) * 4;
        p[i] = one.B; p[i + 1] = one.G; p[i + 2] = one.R; p[i + 3] = 255;
      }
    return BitmapSource.Create(60, 90, 96, 96, PixelFormats.Bgra32, null, p, 240);
  }
  static void Colours() {
    Color red = Color.FromRgb(200, 20, 30), blue = Color.FromRgb(20, 40, 190), grey = Color.FromRgb(120, 120, 120);
    Ok("rgb", Tint.Rgb(0, 1, 1) == Colors.Red && Tint.Rgb(120, 1, 1) == Colors.Lime && Tint.Rgb(240, 1, 1) == Colors.Blue
        && Tint.Rgb(60, 1, 1) == Colors.Yellow && Tint.Rgb(77, 0, 1) == Colors.White);
    Ok("grey has no colour", Tint.Of(Plain(grey), false) == null && Tint.Of(null, false) == null);
    var a = Tint.Of(Plain(red, grey, grey), false).Value;
    Ok("red " + a, a.R > a.G + 40 && a.R > a.B + 40);
    var b = Tint.Of(Plain(blue, blue, red), false).Value;
    Ok("blue wins " + b, b.B > b.R + 40);
    foreach (var c in new[] { red, blue, Colors.Gold, Colors.Lime, Colors.Purple, Colors.Cyan }) {
      Ok("can be read on dark: " + c, Theme.Light(Tint.Of(Plain(c), false).Value) > .55);
      Ok("can be read on light: " + c, Theme.Light(Tint.Of(Plain(c), true).Value) < .5);
    }
    Settings.Set("accent", "game");
    Theme.Apply();
    Theme.Follow(red);
    Same("the brush changes", ((SolidColorBrush)Theme.Accent).Color, red);
    Same("text on it", ((SolidColorBrush)Theme.OnAccent).Color, Colors.White);
    Theme.Follow(null);
    Same("back to the theme", ((SolidColorBrush)Theme.Accent).Color, Theme.C("#F2F2F0"));
    Settings.Set("accent", "");
    Theme.Apply();
    Theme.Follow(red);
    Same("turned off: nothing changes", ((SolidColorBrush)Theme.Accent).Color, Theme.C("#F2F2F0"));
    Theme.Apply();
  }
  static void GameSound() {
    string now = "speakers";
    int used = 0;
    var oldNow = Together.Now;
    var oldUse = Together.Use;
    Together.Now = () => now;
    Together.Use = id => { used++; if (id == "gone") return false; now = id; return true; };
    var g = Library.AddFile(Exe(@"Loud\Loud.exe"), false);
    Together.Before(g);
    Together.After();
    Same("nothing was asked", used, 0);
    g.Sound = "HEADSET";
    g.With = @"C:\nowhere\tool.exe";
    Library.Keep(g);
    Library.Load();
    g = Library.Find(g.Id);
    Same("kept", g.Sound + g.With, @"HEADSETC:\nowhere\tool.exe");
    Together.Before(g);
    Same("switched", now, "HEADSET");
    Together.After();
    Same("returned", now, "speakers");
    Together.Before(g);
    now = "tv";
    Together.After();
    Same("chosen by hand: stays", now, "tv");
    now = "headset";
    used = 0;
    Together.Before(g);
    Together.After();
    Same("already there", used + now, "0headset");
    now = "speakers";
    Together.Before(g);
    Together.Before(new Game { Id = "x", Sound = "tv" });      // another game without closing the first one
    Together.After();
    Same("returns to the very first one", now, "speakers");
    g.Sound = "gone";
    Together.Before(g);
    Together.After();
    Same("the output is not there any more", now, "speakers");
    Together.Now = oldNow;
    Together.Use = oldUse;
    Library.RemoveManual(g);
  }
  static void OneButton() {
    string repo = AppInfo.Repo, me = System.Reflection.Assembly.GetExecutingAssembly().Location, v = "v" + AppInfo.Version;
    AppInfo.Repo = "someone/launcher";
    var fetch = Updates.Fetch;
    try {
      string a = new string('a', 64), b = new string('b', 64);
      Func<string, string, string, Release> read = (digest, body, url) => Updates.Read("{\"tag_name\":\"v9.0.0\",\"body\":" + J.Text(body)
          + ",\"assets\":[{\"name\":\"other.zip\",\"browser_download_url\":\"https://x\"},{\"name\":\"" + AppInfo.Name + ".exe\",\"digest\":\""
          + digest + "\",\"browser_download_url\":\"" + url + "\"}]}", "0.1.0");
      string good = "https://github.com/someone/launcher/releases/download/v9.0.0/" + AppInfo.Name + ".exe";
      Same("the file", read("sha256:" + a, "", good).Url, good);
      Same("a file from elsewhere", read("sha256:" + a, "", "https://github.com/another/launcher/releases/download/v9/x.exe").Url, "");
      Same("the sum of GitHub", read("sha256:" + a, "", good).Sum, a);
      Same("the sum in the notes", read("", "Text\nSHA-256: " + b.ToUpperInvariant(), good).Sum, b);
      Same("both the same", read("sha256:" + a, "SHA-256: " + a, good).Sum, a);
      Same("two different sums: not trusted", read("sha256:" + a, "SHA-256: " + b, good).Sum, "");
      Same("no sum", read("", "nothing", good).Sum, "");
      Same("plain notes", read("", "## New\r\n\r\n- **One** thing\r\n* `two`\r\nSHA-256: " + a, good).Notes, "New\nOne thing\ntwo");
      Same("no files yet", Updates.Read("{\"tag_name\":\"v9.0.0\"}", "0.1.0").Url, "");
      // The program itself stands in for a new version
      byte[] file = File.ReadAllBytes(me);
      string sum;
      using (var h = System.Security.Cryptography.SHA256.Create()) sum = BitConverter.ToString(h.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
      Updates.Fetch = u => file;
      string exe = Put(@"update\app.exe", "old");
      Same("a wrong sum", Updates.Bring(new Release { Tag = v, Url = good, Sum = a }, exe), "update.wrong");
      Same("no sum, no change", Updates.Bring(new Release { Tag = v, Url = good }, exe), "update.wrong");
      Same("another version inside", Updates.Bring(new Release { Tag = "v9.0.0", Url = good, Sum = sum }, exe), "update.wrong");
      Ok("nothing is left", File.ReadAllText(exe) == "old" && Directory.GetFiles(Path.GetDirectoryName(exe)).Length == 1);
      Same("the right file", Updates.Bring(new Release { Tag = v, Url = good, Sum = sum }, exe), null);
      Settings.Set("guard", true);
      Updates.Put(exe);
      Ok("in its place", new FileInfo(exe).Length == file.Length && File.ReadAllText(exe + ".old") == "old");
      Guard.Tidy(exe);
      Same("tidy", Directory.GetFiles(Path.GetDirectoryName(exe)).Length, 1);
      Ok("the way back", Guard.Swap(exe) && File.ReadAllText(exe) == "old" && Guard.Tell());
      Settings.Quiet("updateSeen", "v9.0.0");
      Same("waiting", Updates.Waiting, "v9.0.0");
      Settings.Quiet("updateSeen", v);
      Same("already installed", Updates.Waiting, "");
      Settings.Clear("updateSeen");
    } finally { Updates.Fetch = fetch; AppInfo.Repo = repo; }
    Ok("what is new: only after an update", WhatsNew.Due("0.0.9", "0.1.0") && !WhatsNew.Due("", "0.1.0") && !WhatsNew.Due("0.1.0", "0.1.0")
        && !WhatsNew.Due("0.2.0", "0.1.0"));
    Ok("this version says what is new", WhatsNew.Lines(AppInfo.Version).Count > 0 && WhatsNew.Lines("9.9.9").Count == 0);
  }
  static void Comfort() {
    Ok("not changed", !Settings.Own("tile"));
    Settings.Set("tile", "large");
    Ok("changed", Settings.Own("tile"));
    Settings.Clear("tile");
    Ok("as it was", !Settings.Own("tile") && Settings.Str("tile") == "medium");
    Settings.Set("tile", "medium");
    Ok("the same by hand", !Settings.Own("tile"));
    Settings.Set("bigText", true);
    Settings.Load();
    Ok("the old switch", Settings.Str("textSize") == "115" && Settings.Get("bigText") == null);
    Settings.Set("textSize", "100");
    Same("usual", Ui.Size(20) + " " + Ui.Size(40), "20 40");
    Settings.Set("textSize", "130");
    Same("very large", Ui.Size(20) + " " + Ui.Size(24) + " " + Ui.Size(40), "26 26 40");
    Settings.Clear("textSize");
    Same("steps of Windows", string.Join(" ", new[] { 100, 107, 115, 125, 225 }.Select(n => Ui.Step(n).ToString(System.Globalization.CultureInfo.InvariantCulture))), "1 1 1.15 1.3 1.3");
    Ok("found", Setup.Fits("Start with Windows Starts minimized", "windows start") && Setup.Fits("Größer", "grosser") && Setup.Fits("Геймпад", "utqvgfl")
        && !Setup.Fits("Start with Windows", "sound"));
    // every week
    Settings.Set("firstRun", false);
    var day = new DateTime(2026, 5, 1, 12, 0, 0);
    Ok("the first copy", Backup.Weekly(day) != null && Backup.Weekly(day.AddDays(6)) == null);
    for (int k = 1; k < 8; k++) Ok("week " + k, Backup.Weekly(day.AddDays(7 * k)) != null);
    Ok("five are kept", Backup.Copies.Count == 5 && Backup.When(Backup.Copies[0]) == day.AddDays(49) && Backup.When(Backup.Copies[4]) == day.AddDays(21));
    Ok("the clock was wrong", Backup.Weekly(day.AddDays(10)) != null);
    Same("a copy is whole", Backup.Restore(Backup.Copies[0]), null);
    Settings.Set("backupWeekly", false);
    Same("switched off", Backup.Weekly(day.AddDays(900)), null);
    Settings.Clear("backupWeekly");
    Directory.Delete(Paths.In("copies"), true);
    // do not disturb
    Ok("usually not", !Dnd.On);
    Settings.Set("dnd", true);
    Ok("on", Dnd.On);
    Settings.Clear("dnd");
    // the check of everything
    var s = Check.Make(null, 2);
    Ok("the check: " + string.Join("; ", s.Lines.Select(x => x.Title)), s.Lines.Count >= 6 && s.Lines.All(x => x.Title != "" && x.Icon != ""));
    Ok("what is wrong comes first", s.Lines.SkipWhile(x => !x.Dim).All(x => x.Dim));
    Ok("without a graphics card", Check.Make(null, 0).Lines.Any(x => !x.Dim && x.Title == L.T("check.nocard")));
    Ok("no games", Library.Games().Count > 0 || s.Lines.Any(x => !x.Dim && x.Title == L.T("empty.title")));
  }
  static void Leaving() {
    var v = Installed.Values(@"C:\Apps\YakL.exe", 2048000);
    Same("the line for Windows", v["DisplayName"] + "|" + v["DisplayVersion"] + "|" + v["UninstallString"] + "|" + v["InstallLocation"] + "|" + v["EstimatedSize"],
        AppInfo.Name + "|" + AppInfo.Version + "|\"C:\\Apps\\YakL.exe\" --uninstall|C:\\Apps|2000");
    string me = System.Reflection.Assembly.GetExecutingAssembly().Location, other = Put(@"leave\other.exe", "x");
    Ok("only this program", Remover.Ours(me) && !Remover.Ours(other) && !Remover.Ours(In("none.exe")));
    Ok("another file stays", !Remover.Finish(other, false, "none", 1) && File.Exists(other));
    string dir = In("leave", AppInfo.Name), exe = Path.Combine(dir, "a.exe");
    Directory.CreateDirectory(dir);
    File.Copy(me, exe);
    using (File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read)) Ok("still in use", !Remover.Finish(exe, false, "none", 1) && File.Exists(exe));
    File.WriteAllText(exe + ".old", "x");
    Ok("gone with its empty folder", Remover.Finish(exe, false, "none", 2) && !Directory.Exists(dir));
    Put(@"leave\" + AppInfo.Name + @"\cache\a.txt", "x");
    Put(@"leave\Precious\a.txt", "x");
    Remover.Wipe(In("leave", "Precious"), false);
    Remover.Wipe(In("leave", AppInfo.Name), false);
    Ok("only the own folder", File.Exists(In("leave", "Precious", "a.txt")) && !Directory.Exists(In("leave", AppInfo.Name)));
  }
  static void TagsBackup() {
    int told = 0;
    Action count = () => told++;
    Library.Scan();
    Library.Changed += count;
    Same("nothing new", Library.Scan(), 0);
    Library.Changed -= count;
    Same("nothing is drawn again", told, 0);
    var g = Library.AddFile(Exe(@"Tagged\Tagged.exe"), false);
    Library.Tag(g, " Co-op ", true);
    Library.Tag(g, "co-OP", true);
    Library.Tag(g, "Finished", true);
    Library.Tag(g, "  ", true);
    Same("collections", string.Join("|", g.Tags), "Co-op|Finished");
    Library.Load();
    g = Library.Find(g.Id);
    Ok("kept on disk", Library.Tagged(g, "CO-OP") && Library.Tags.Contains("Finished"));
    Library.Tag(g, "finished", false);
    Same("taken out", string.Join("|", Library.Find(g.Id).Tags), "Co-op");
    foreach (string bad in new[] {
      "../settings.json", "art/../../x.png", "art/x.exe", "evil.dll", "themes/a/b/c.json", "C:/x.json",
        "art/..\\..\\x.png", "browser/x.json", "art/ /x.png", "themes/x.png" })
      Ok("not allowed: " + bad, !Backup.Allowed(bad));
    Ok("allowed", Backup.Allowed("settings.json") && Backup.Allowed("art/steam_5/cover.png")
        && Backup.Allowed("themes\\my.json"));
    Settings.Set("theme", "paper");
    Settings.Set("headsetTool", @"C:\x\headsetcontrol.exe");
    Put(Path.Combine(Paths.In("themes"), "mine.json"), "{}");
    string zip = Backup.Save(box, new DateTime(2026, 1, 2, 3, 4, 5));
    Ok("name", zip.EndsWith(" 2026-01-02 03-04-05.zip"));
    Settings.Set("theme", "graphite");
    Library.Tag(g, "Later", true);
    File.Delete(Paths.In("themes", "mine.json"));
    Same("returned", Backup.Restore(zip), null);
    Same("theme", Settings.Str("theme"), "paper");
    Same("collections are back", string.Join("|", Library.Find(g.Id).Tags), "Co-op");
    Ok("own theme is back", File.Exists(Paths.In("themes", "mine.json")));
    Same("no programs from a copy", Settings.Str("headsetTool"), "");
    Ok("the old state is kept", Directory.GetFiles(Paths.In("before restoring"), "*.zip").Length == 1);
    Same("not a zip", Backup.Restore(Put("broken.zip", "x")), "backup.wrong");
    Settings.Set("theme", "graphite");
    File.Delete(Paths.In("themes", "mine.json"));
    Library.RemoveManual(Library.Find(g.Id));
  }
  static void Heroic() {
    string was = Known.AppData;
    Known.AppData = In("HeroicData");
    Same("no Heroic", new HeroicStore().Scan().Count(), 0);
    foreach (string d in new[] { "Quail", "Witch", "Ama", "Own" }) Exe(@"HeroicGames\" + d + @"\game.exe");
    Func<string, string> at = d => In(@"HeroicGames\" + d).Replace("\\", "\\\\");
    Put(@"HeroicData\heroic\legendaryConfig\legendary\installed.json",
        "{\"Quail\":{\"app_name\":\"Quail\",\"title\":\"Quail Game\","
        + "\"install_path\":\"" + at("Quail") + "\",\"is_dlc\":false},\"Extra\":{\"title\":\"Extra\",\"install_path\":\""
            + at("Quail")
        + "\",\"is_dlc\":true},\"Gone\":{\"title\":\"Gone\",\"install_path\":\"D:\\\\no such\",\"is_dlc\":false}}");
    Put(@"HeroicData\heroic\gog_store\installed.json", "{\"installed\":[{\"appName\":\"1207\",\"install_path\":\"" + at("Witch")
        + "\",\"platform\":\"windows\"},{\"appName\":\"999\",\"install_path\":\"" + at("Witch") + "\"}]}");
    Put(@"HeroicData\heroic\store_cache\gog_library.json",
        "{\"games\":[{\"app_name\":\"1207\",\"title\":\"Witch\"}],\"__timestamp\":{}}");
    Put(@"HeroicData\heroic\nile_config\nile\installed.json", "[{\"id\":\"amzn1.x-1\",\"path\":\"" + at("Ama")
        + "\",\"size\":5}]");
    Put(@"HeroicData\heroic\store_cache\nile_library.json", "{\"library\":[{\"app_name\":\"amzn1.x-1\",\"title\":\"Ama\"}]}");
    Put(@"HeroicData\heroic\sideload_apps\library.json",
        "{\"games\":[{\"app_name\":\"abc\",\"title\":\"Own\",\"install\":{\"executable\":\""
        + at("Own") + "\\\\game.exe\"}},{\"app_name\":\"web\",\"title\":\"Web\",\"install\":{\"executable\":\"\"}}]}");
    var l = new HeroicStore().Scan().ToList();
    Same("games", string.Join("|", l.Select(x => x.Name)), "Quail Game|Witch|Ama|Own");
    Same("address", l[0].Uri, "heroic://launch/legendary/Quail");
    Same("folder", l[1].Dir, In(@"HeroicGames\Witch"));
    foreach (string d in new[] { "Zed", "Ito" }) Exe(@"HeroicGames\" + d + @"\game.exe");
    Put(@"HeroicData\heroic\zoom_store\installed.json", "{\"installed\":[{\"appName\":\"z1\",\"install_path\":\"" + at("Zed") + "\"}]}");
    Put(@"HeroicData\heroic\store_cache\zoom_library.json", "{\"games\":[{\"app_name\":\"z1\",\"title\":\"Zed\"}]}");
    Put(@"HeroicData\heroic\store_cache\itchio_library.json", "{\"library\":[{\"app_name\":\"77\",\"title\":\"Ito\",\"is_installed\":true,"
        + "\"install\":{\"install_path\":\"" + at("Ito") + "\"}},{\"app_name\":\"78\",\"title\":\"Not here\",\"is_installed\":false,"
        + "\"install\":{}},{\"app_name\":\"79\",\"title\":\"Gone\",\"is_installed\":true,\"install\":{\"install_path\":\"C:\\\\No\\\\Way\"}}]}");
    l = new HeroicStore().Scan().ToList();
    Same("newer sources", string.Join("|", l.Select(x => x.Name + "=" + x.Uri.Substring(16))),
        "Quail Game=legendary/Quail|Witch=gog/1207|Zed=zoom/z1|Ito=itchio/77|Ama=nile/amzn1.x-1|Own=sideload/abc");
    Ok("addresses may be opened", l.All(x => Runner.GoodUri(x.Uri)));
    Ok("off by default", !Stores.On("heroic"));
    Settings.Set("heroic", true);
    Ok("switched on", Stores.On("heroic"));
    Settings.Set("heroic", false);
    Put(@"HeroicData\heroic\gog_store\installed.json", "{broken");
    Ok("a damaged file", new HeroicStore().Scan().Count() >= 3);
    Known.AppData = was;
  }
  static void Choosing() {
    foreach (string f in new[] {
      @"Start\Alpha.lnk", @"Start\Beta\Beta.lnk", @"Start\Beta\Uninstall Beta.lnk", @"Start\Startup\Hidden.lnk",
          @"Start\Beta\alpha.lnk"
    }) Put(f, "x");
    var was = Picker.Menus_;
    Picker.Menus_ = new[] { In("Start") };
    Same("programs", string.Join("|", Picker.Programs().Select(Path.GetFileNameWithoutExtension)), "Alpha|Beta");
    Picker.Menus_ = was;
    Ok("masks", Picker.Fits("a.PNG", "*.jpg;*.png") && !Picker.Fits("a.txt", "*.png") && Picker.Fits("HeadsetControl-2.exe",
        "headsetcontrol*.exe") && !Picker.Fits("other.exe", "headsetcontrol*.exe"));
    Put(@"Tree\one\a.exe", "x");
    Put(@"Tree\b.exe", "x");
    Put(@"Tree\c.txt", "x");
    string got = null;
    var s = Picker.Look(null, "t", In("Tree"), "*.exe", f => got = f);
    Same("files", string.Join("|", s.Lines.Skip(1).Select(x => x.Title)), "one|b.exe");
    s = Picker.Look(null, "t", In("Tree"), null, f => got = f);
    Same("folders", s.Lines.Count + s.Lines[2].Title, "3one");
    Ok("a folder that is gone", Picker.Look(null, "t", In("No such"), null, f => got = f).Lines.Count >= 1);
    Ok("drives", Picker.Look(null, "t", "", null, f => got = f).Lines.Count > 1);
  }
  static byte[] SfoFile(params string[] pairs) {
    var keys = new List<byte>();
    var data = new List<byte>();
    var rows = new List<byte>();
    for (int k = 0; k < pairs.Length; k += 2) {
      byte[] v = Encoding.UTF8.GetBytes(pairs[k + 1] + "\0");
      rows.AddRange(BitConverter.GetBytes((ushort)keys.Count));
      rows.AddRange(BitConverter.GetBytes((ushort)0x0204));
      foreach (int x in new[] { v.Length, v.Length, data.Count }) rows.AddRange(BitConverter.GetBytes(x));
      keys.AddRange(Encoding.UTF8.GetBytes(pairs[k] + "\0"));
      data.AddRange(v);
    }
    var b = new List<byte>();
    int from = 20 + rows.Count;
    foreach (int x in new[] { 0x46535000, 0x101, from, from + keys.Count, pairs.Length / 2 }) b.AddRange(BitConverter.GetBytes(x));
    return b.Concat(rows).Concat(keys).Concat(data).ToArray();
  }
  static void Folders3() {
    var sfo = SfoFile("CATEGORY", "DG", "TITLE", "Paper\nMoon ™", "TITLE_ID", "TEST00001");
    Same("sfo", EmuStore.Sfo(sfo, "TITLE") + "|" + EmuStore.Sfo(sfo, "TITLE_ID") + "|" + EmuStore.Sfo(sfo, "NONE"), "Paper Moon ™|TEST00001|");
    for (int k = 0; k < sfo.Length; k++) EmuStore.Sfo(sfo.Take(k).ToArray(), "TITLE");      // cut off anywhere: no crash
    Put(@"Ps3\Disc Game v1.2\PS3_GAME\USRDIR\EBOOT.BIN", "x");
    Put(@"Ps3\dev_hdd0\game\TEST00001\USRDIR\EBOOT.BIN", "x");
    File.WriteAllBytes(In(@"Ps3\dev_hdd0\game\TEST00001\PARAM.SFO"), sfo);
    Put(@"Ps3\dev_hdd0\game\TEST00001\ICON0.PNG", "x");
    Put(@"WiiU\Hill Kart (USA)\code\prog.rpx", "x");
    string ps = Exe(@"Rpcs3\rpcs3.exe"), cemu = Exe(@"Cemu\Cemu.exe");
    EmuStore.Save(new[] { new Emulator { Exe = ps, Folder = In("Ps3") }, new Emulator { Exe = cemu, Folder = In("WiiU") } });
    var l = new EmuStore().Scan().OrderBy(g => g.Name).ToList();
    Same("folders are games", string.Join("|", l.Select(g => g.Name)), "Disc Game v1.2|Hill Kart|Paper Moon ™");
    Ok("started by its program", l.Count == 3 && l[2].Args.Contains(@"TEST00001\USRDIR\EBOOT.BIN") && l[2].Args.Contains("--no-gui"));
    Same("its own picture", EmuStore.Beside(l[2].Rom), In(@"Ps3\dev_hdd0\game\TEST00001\ICON0.PNG"));
    Same("no picture", EmuStore.Beside(l[0].Rom), null);
    EmuStore.Save(new Emulator[0]);
  }
  static void OwnShots() {
    int age = 0;
    Action<string> shot = f => File.SetLastWriteTimeUtc(Put(f, "x"), new DateTime(2026, 1, 1).AddDays(-age++));
    shot(@"St\userdata\5\760\remote\620\screenshots\a.jpg");
    shot(@"St\userdata\5\760\remote\620\screenshots\thumbnails\a.jpg");
    shot(@"St\userdata\5\760\remote\621\screenshots\other.jpg");
    shot(@"Videos\NVIDIA\Snow Fox®\b.png");
    shot(@"Videos\NVIDIA\Snow Fox 2\wrong.png");
    shot(@"Videos\Captures\Snow Fox 2026-01-02 10-11-12.png");
    shot(@"Videos\Captures\Snow Foxes 2026-01-02 10-11-12.png");
    shot(@"Videos\Captures\Snow Fox 2026-01-02.mp4");
    shot(@"Docs\GOG Galaxy\Screenshots\Snow Fox\d.JPG");
    shot(@"Fox\Screenshots\e.png");
    var g = new Game { Id = "x", Name = "Snow Fox", SteamId = "620", Dir = In("Fox") };
    Same("found, the newest first", string.Join("|", Shots.Find(g, In("St")).Select(Path.GetFileName)),
        "a.jpg|b.png|Snow Fox 2026-01-02 10-11-12.png|d.JPG|e.png");
    Same("nothing", Shots.Find(new Game { Id = "y", Name = "Ab" }, "").Count, 0);
  }
  static void Zip(string file, params string[] inside) {
    Directory.CreateDirectory(Path.GetDirectoryName(In(file)));
    using (var z = new ZipArchive(File.Create(In(file)), ZipArchiveMode.Create))
      foreach (string s in inside) using (var w = new StreamWriter(z.CreateEntry(s).Open())) w.Write("x");
  }
  static void Packed() {
    Zip(@"Packed\Snow Cart (Europe).zip", "readme.txt", "Snow Cart (Europe).sfc");
    Zip(@"Packed\Pocket Tale (USA).zip", "sub/Pocket Tale.gba");
    Zip(@"Packed\arcade.zip", "ic1.bin", "ic2.bin");
    Zip(@"Packed\photos.zip", "a.jpg");
    Put(@"Packed\broken.zip", "not an archive");
    string ra = Exe(@"RaZip\retroarch.exe");
    Exe(@"RaZip\cores\snes9x_libretro.dll");
    Exe(@"RaZip\cores\mgba_libretro.dll");
    EmuStore.Save(new[] { new Emulator { Exe = ra, Folder = In("Packed") } });
    var l = new EmuStore().Scan().OrderBy(g => g.Name).ToList();
    Same("packed games", string.Join("|", l.Select(g => g.Name + "=" + Regex.Match(g.Args, @"(\w+)_libretro").Groups[1].Value)),
        "Pocket Tale=mgba|Snow Cart=snes9x");
    Ok("their covers", EmuStore.CoverUrl(l[1].Rom).EndsWith("Snow%20Cart%20%28Europe%29.png")
        || EmuStore.CoverUrl(l[1].Rom).EndsWith("Snow%20Cart%20(Europe).png"));
    EmuStore.Save(new Emulator[0]);
    Same("old and new pcsx2", EmuStore.DefaultArgs("pcsx2.exe") + EmuStore.DefaultArgs("pcsx2-qt.exe"),
        "--nogui --fullboot --fullscreen \"{file}\"-batch -fullscreen -- \"{file}\"");
  }
  static void Emulators() {
    Folders3();
    Packed();
    string ra = Exe(@"Emu\retroarch\retroarch.exe"), dol = Exe(@"Emu\Dolphin-x64\Dolphin.exe");
    Exe(@"Emu\retroarch\cores\mgba_libretro.dll");
    foreach (string f in new[] {
      "Lake Legend, The (Europe) [!].gba", "Fast Fox (USA) (Rev 1).GBA", "Only Text.txt", "Old Box.nes",
      @"discs\Long Tale (Disc 1).chd", @"discs\Long Tale (Disc 2).chd", @"discs\Long Tale.m3u"
    }) Put(@"Roms\" + f, "x");
    Same("title", EmuStore.Title("Lake Legend, The (Europe) [!].gba"), "The Lake Legend");
    Same("title, version", EmuStore.Title("Fast Fox (USA) (Rev 1).gba"), "Fast Fox");
    Same("title of brackets only", EmuStore.Title("(1).gba"), "(1)");
    Same("files", EmuStore.Files(In("Roms")).Count, 4);
    Settings.Set("emus", new object[0]);
    EmuStore.Save(new[] { new Emulator { Exe = ra, Folder = In("Roms") } });
    var l = new EmuStore().Scan().ToList();
    Same("only games with a core", string.Join("|", l.Select(g => g.Name).OrderBy(x => x)), "Fast Fox|The Lake Legend");
    var one = l.First(g => g.Name == "Fast Fox");
    Same("command", one.Args, "-f -L \"" + In(@"Emu\retroarch\cores\mgba_libretro.dll") + "\" \""
        + In(@"Roms\Fast Fox (USA) (Rev 1).GBA") + "\"");
    Same("dolphin", EmuStore.Line(new Emulator { Exe = dol }, @"D:\a b.rvz"), "-b -e \"D:\\a b.rvz\"");
    Same("own options without a place for the game", EmuStore.Line(new Emulator { Exe = dol, Args = "-x" }, @"D:\a.rvz"),
        "-x \"D:\\a.rvz\"");
    Same("cover address", EmuStore.CoverUrl(@"D:\A & B (USA).gba"), "https://raw.githubusercontent.com/libretro-thumbnails/"
        + "Nintendo_-_Game_Boy_Advance/master/Named_Boxarts/A%20_%20B%20%28USA%29.png");
    Same("a link to another cover", EmuStore.Same("https://x/y/a.png", Encoding.UTF8.GetBytes("b c.png")),
        "https://x/y/b%20c.png");
    Same("not a link", EmuStore.Same("https://x/y/a.png", Encoding.UTF8.GetBytes("../b.png")), null);
    Put(@"Roms\covers\Fast Fox (USA) (Rev 1).png", "x");
    Ok("cover beside the game", (Online.Local(one, "cover") ?? "").EndsWith("Fast Fox (USA) (Rev 1).png"));
    Ok("not looked up on Steam", Online.AppId(one) == "");
    var back = Game.Unpack(J.Parse(J.Text(one.Pack())));
    Same("kept in the list", back.Rom, one.Rom);
    EmuStore.Save(new Emulator[0]);
  }
  static void OwnStart() {
    string a = Exe(@"Two\Game\a.exe"), b = Exe(@"Two\Game\b.exe");
    var g = new Game { Id = "folder:two", Store = "folder", Name = "Two", Exe = a, Args = "-x", Dir = In(@"Two\Game") };
    Ok("own file is allowed", g.Own && g.Program == a && g.Options == "-x");
    g.OwnExe = b;
    g.OwnArgs = "-windowed";
    Same("own file", g.Program, b);
    Same("own options", g.Options, "-x -windowed");
    Ok("a store game is started by its store", !new Game { Uri = "steam://rungameid/1", Exe = a, Store = "steam" }.Own);
    Ok("moved to programs", !g.IsApp);
    g.Kind = "app";
    Ok("moved to programs", g.IsApp && !J.Bool(g.Pack(), "IsApp"));
    var p = new Game { IsApp = true };
    p.Kind = "game";
    Ok("moved to games", !p.IsApp && J.Bool(p.Pack(), "IsApp"));
    Settings.Set("folders", new[] { In("Two") });
    Ok("a folder with games is shared", Folders.Shared(In("Two")));
    Ok("a folder above it as well", Folders.Shared(box));
    Ok("a folder of one game is not", !Folders.Shared(In(@"Two\Game")));
    Ok("Windows is shared", Folders.Shared(Environment.SystemDirectory));
    var add = Library.AddFile(Exe(@"Two\loose.exe"), false);
    Same("a file right in the shared folder", add.Dir, "");
    Library.AddTime(add.Id, 120);
    Same("time", Library.Find(add.Id).Seconds, 120L);
    Library.RemoveManual(add);
    Same("power", Power.Command("off") + "|" + Power.Command("restart") + "|" + Power.Command("sleep"), "/s /t 0|/r /t 0|");
  }
  static void CrashWishMusic() {
    string dir = @"D:\G\Game";
    Func<string, string, string, string> why = (code, module, path) => Crash.Reason(code, module, path, dir, false, false, false);
    Same("plain", why("c0000005", "game.exe", dir + @"\game.exe"), "game");
    Same("overlay", why("c0000005", "GameOverlayRenderer64.dll", @"C:\Steam\GameOverlayRenderer64.dll"), "overlay");
    Same("mod", why("c0000005", "x.dll", dir + @"\BepInEx\x.dll"), "mod");
    Same("a system file is not a mod", why("c0000005", "winmm.dll", @"C:\Windows\System32\winmm.dll"), "game");
    Same("driver", why("0xC0000005", "nvwgf2umx.dll", @"C:\Windows\nvwgf2umx.dll"), "graphics");
    Same("no file", why("c0000135", "", ""), "files");
    Same("disk", why("c0000006", "", ""), "disk");
    Same("hang", Crash.Reason("", "", "", dir, true, false, false), "hang");
    Same("memory first", Crash.Reason("c0000005", "nvwgf2umx.dll", "", dir, false, true, true), "memory");
    foreach (string r in new[] { "memory", "overlay", "mod", "graphics", "disk", "files", "hang", "game" })
      Ok("text for " + r, L.T("crash." + r) != "crash." + r && L.T("crash." + r + ".tip") != "crash." + r + ".tip");
    string which;
    Same("the real log is readable, nothing from an unknown folder", Crash.Look(In("nowhere"), DateTime.Now.AddDays(-2),
        out which), null);

    var found = Wishes.Found("{\"items\":[{\"type\":\"app\",\"id\":5,\"name\":\"A\",\"tiny_image\":\"https://a.steamstatic.com/a.jpg\"},{\"type\":\"sub\",\"id\":6,\"name\":\"B\"}]}");
    Same("search", string.Join("|", found.Select(x => x.Id + x.Name)), "5A");
    var p = Wishes.Prices("{\"5\":{\"success\":true,\"data\":{\"price_overview\":{\"discount_percent\":75,\"initial_formatted\":\"$20\",\"final_formatted\":\"$5\"}}},\"7\":{\"success\":true,\"data\":[]},\"8\":{\"success\":false}}");
    Same("prices", p.Count + " " + p["5"].Off + " " + p["5"].Now + " " + p["5"].Was, "1 75 $5 $20");
    Ok("added once", Wishes.Add(found[0]) && !Wishes.Add(found[0]) && Wishes.All.Count == 1);
    Wishes.Remove("5");
    foreach (bool big in new[] { false, true }) {
      Settings.Set("textSize", big ? "130" : "100");
      var three = Ui.Wrap(string.Join(" ", Enumerable.Repeat("lantern", 200)), 19, Theme.Ink, 720);
      Ui.Lines(three, 3);
      three.Measure(new Size(720, 200));
      Same("three whole lines, big " + big, Math.Round(three.DesiredSize.Height / three.LineHeight), 3.0);
    }
    Settings.Clear("textSize");
    Same("removed", Wishes.All.Count, 0);
    // The list of a Steam account
    Put(@"StW\config\loginusers.vdf", "\"users\"\n{\n\t\"76561190000000001\"\n\t{\n\t\t\"MostRecent\"\t\t\"0\"\n\t}\n\t\"76561190000000002\"\n\t{\n\t\t\"MostRecent\"\t\t\"1\"\n\t}\n}");
    Same("account", Wishes.Account(In("StW")) + "|" + Wishes.Account(In("nothing")) + "|" + Wishes.Account(""), "76561190000000002||");
    Same("numbers in order", string.Join(",", Wishes.Ids("{\"response\":{\"items\":[{\"appid\":7,\"priority\":0},{\"appid\":8,\"priority\":2},{\"appid\":9,\"priority\":1}]}}")), "9,8,7");
    Same("hidden profile", Wishes.Ids("{\"response\":{}}").Count, 0);
    var named = Wishes.Named("{\"response\":{\"store_items\":[{\"appid\":9,\"name\":\"Nine\",\"assets\":{\"asset_url_format\":\"steam/apps/9/${FILENAME}?t=1\",\"small_capsule\":\"ab/capsule_231x87.jpg\"}},{\"appid\":8,\"name\":\"\"},{\"appid\":7,\"name\":\"Seven\"}]}}");
    Same("names", string.Join("|", named.Select(x => x.Id + x.Name + (x.Picture.EndsWith("/steam/apps/9/ab/capsule_231x87.jpg?t=1") ? "+" : ""))), "9Nine+|7Seven");
    Same("added together", Wishes.AddAll(named) + "," + Wishes.AddAll(named), "2,0");
    foreach (var x in named) Wishes.Remove(x.Id);
    Wishes.Add(found[0]);

    var g = new Game { Id = "m", Name = "Song: Game" };
    Same("no music", Tunes.Mine(g).Count, 0);
    Directory.CreateDirectory(Music.DirOf(g));
    File.WriteAllText(Path.Combine(Music.DirOf(g), "note.txt"), "");
    Same("a text is not music", Tunes.Mine(g).Count, 0);
    File.WriteAllText(Path.Combine(Music.DirOf(g), "a.MP3"), "");
    Ok("music", Tunes.Mine(g).Single().Url.EndsWith("a.MP3"));
  }
  static void OneTile() {
    Settings.Set("twins", true);
    Func<string, string, string, string, Game> make = (id, store, name, steam) =>
        new Game { Id = id, Store = store, Name = name, SteamId = steam, Dir = @"D:\" + id };
    var a = make("a", "steam", "Deep Hole", "700"); var b = make("b", "epic", "DEEP HOLE™", ""); var c = make("c", "folder", "Deep Hole GOTY", "700");
    var d = make("d", "gog", "Other", "");
    a.Seconds = 100; b.Seconds = 50; b.Last = 900; a.Last = 500;
    var all = new List<Game> { a, b, c, d };
    var l = Twins.Fold(all);
    Same("one tile", string.Join("", l.Select(g => g.Id)), "bd");
    Same("time together", b.Played + "|" + b.LastTime + "|" + b.Copies.Count + "|" + (d.Copies == null), "150|900|3|True");
    c.Main = true;
    Same("the chosen copy", string.Join("", Twins.Fold(all).Select(g => g.Id)) + c.Played + (b.Copies == null) + b.Played, "cd150True50");
    // two groups that turn out to be one
    var x = make("x", "steam", "First", "1"); var y = make("y", "epic", "Second", ""); var z = make("z", "folder", "Second", "1");
    Same("joined", Twins.Groups(new List<Game> { x, y, z }).Single().Count, 3);
    Settings.Set("twins", false);
    Same("switched off", Twins.Fold(all).Count + "|" + (c.Copies == null), "4|True");
    Settings.Set("twins", true);
    var rom = make("r", "folder", "Deep Hole", ""); rom.Rom = "x.nes";
    Same("a console game is another one", Twins.Groups(new List<Game> { a, rom }).Count, 0);
  }
  static void NewerVersions() {
    Func<string, string> n = s => { var v = Versions.Numbers(s); return v == null ? "-" : string.Join(".", v); };
    Same("numbers", n("Patch v1.6.2 is here") + "|" + n("Update 12") + "|" + n("Hotfix 1.05") + "|" + n("costs $5,99.10"), "1.6.2|-|1.5|-");
    Ok("compare", Versions.Compare(new[] { 1, 6 }, new[] { 1, 6, 48 }) == 0 && Versions.Compare(new[] { 1, 10 }, new[] { 1, 9 }) > 0);
    Func<string, string, string> acf = (flags, want) => {
      var s = Versions.Steam("\"AppState\" { \"StateFlags\" \"" + flags + "\" \"buildid\" \"10\" \"TargetBuildID\" \"" + want + "\" }");
      return s.Key + s.Up;
    };
    Same("steam", acf("4", "10") + acf("4", "0") + acf("6", "0") + acf("4", "11"), "ver.lastFalsever.lastFalsever.steamTruever.steamTrue");
    Same("steam, no record", Versions.Steam("junk"), null);
    var day = new DateTime(2026, 5, 10);
    Func<int, string, int, NewsItem> it = (kind, name, days) => new NewsItem { Kind = kind, Name = name, Title = "перевод", Date = day.AddDays(days) };
    var news = new List<NewsItem> { it(12, "Update 1.7", 0), it(12, "Beta 1.9 test", 1), it(28, "Buy version 3.0", 2), it(13, "Patch 1.6.9", -5) };
    var r = Versions.News("v1.6.2", day, news);
    Same("a newer number", r.Key + r.A + "/" + r.B, "ver.number1.7/1.6.2");
    Same("the same number", Versions.News("1.7.0.55", day, news).Key, "ver.last");
    Same("by date", Versions.News("", day.AddDays(-30), news).Key + Versions.News("", day.AddDays(3), news).Key, "ver.datever.last");
    Same("no news about updates", Versions.News("1.0", day, new List<NewsItem> { it(28, "Sale", 0) }), null);
    // mods
    long t0 = 1700000000;
    var m = Mods.Next(null, "1", t0, 0, new List<long> { t0 - 5, t0 - 9 });
    Same("seen for the first time", m.At + "|" + m.Old, "0|0");
    m = Mods.Next(m, "2", t0, t0 - 50, new List<long> { t0 - 5, t0 + 9 });
    Same("the game is newer", m.At + "|" + m.Old + "|" + m.All, t0 + "|1|2");
    var again = Mods.Next(m, "2", t0 + 99, t0 - 50, new List<long> { t0 - 5, t0 + 9 });
    Same("still so", again.At + "|" + again.Old, t0 + "|1");
    Same("mods were updated", Mods.Next(m, "2", t0, t0 - 50, new List<long> { t0 + 5, t0 + 9 }).At, 0L);
    Same("played after it", Mods.Next(m, "2", t0, t0 + 50, new List<long> { t0 - 5 }).At, 0L);
    Same("workshop", string.Join(",", Mods.Workshop("\"AppWorkshop\" { \"WorkshopItemsInstalled\" { \"1\" { \"timeupdated\" \"7\" } \"2\" { \"timeupdated\" \"9\" } } }")), "7,9");
    Directory.CreateDirectory(In(@"Modded\Mods\one"));
    var g = new Game { Id = "folder:mod", Store = "folder", Name = "Modded", Dir = In("Modded"), Exe = Exe(@"Modded\m.exe") };
    Same("folder of mods", Mods.Folder(g), In(@"Modded\Mods"));
    Put(@"Modded\version.txt", "1.0.1");
    Mods.Refresh(new List<Game> { g });
    Ok("quiet at first", Mods.Warn(g) == null);
    Directory.SetLastWriteTimeUtc(In(@"Modded\Mods\one"), DateTime.UtcNow.AddDays(-9));
    Put(@"Modded\version.txt", "1.0.2");
    File.SetLastWriteTime(g.Exe, DateTime.Now.AddDays(-1));
    Mods.Refresh(new List<Game> { g });
    Ok("warning", Mods.Warn(g) != null && Mods.Warn(g).Old == 1);
    Settings.Set("mods", false);
    Ok("switched off", Mods.Warn(g) == null);
    Settings.Set("mods", true);
    Mods.Fine(g);
    Ok("agreed", Mods.Warn(g) == null);
    Mods.Refresh(new List<Game> { g });
    Ok("does not come back", Mods.Warn(g) == null);
    Settings.Set("versions", false);
    Same("versions off", Versions.About(g, news), null);
    Settings.Set("versions", true);
  }
  static void WhoAndBack() {
    Ok("another program", Thief.Guilty(false, "Chrome_WidgetWin_1", false, true, false) && Thief.Guilty(false, null, false, true, true));
    Ok("the player himself", !Thief.Guilty(true, "x", false, true, false) && !Thief.Guilty(false, "x", true, true, false)
        && !Thief.Guilty(false, "Shell_TrayWnd", false, true, false) && !Thief.Guilty(false, "x", false, false, true));
    var g = new Game { Id = "folder:t", Name = "T" };
    Settings.Set("thief", true);
    Thief.Tell(g, "Updater", @"C:\u.exe");
    Thief.Tell(g, "Updater", @"C:\u.exe");
    Same("counted", Thief.Of(g).Times, 2);
    Settings.Set("thief", false);
    Ok("switched off", Thief.Of(g) == null);
    Settings.Set("thief", true);
    Thief.Forget(g);
    Ok("forgotten", Thief.Of(g) == null);
    Ok("manifest", NoAsk.Asks("<x level='requireAdministrator'/>") && NoAsk.Asks("highestAvailable") && !NoAsk.Asks("asInvoker"));
    Ok("a usual program does not ask", !NoAsk.Wants(typeof(Tests).Assembly.Location) && !NoAsk.Wants(@"Q:\no.exe"));
    Settings.Set("noAsk", true);
    g.NoAsk = true; g.Exe = @"D:\a.exe";
    Ok("for one game", NoAsk.For(g));
    Settings.Set("noAsk", false);
    Ok("switched off", !NoAsk.For(g));
    Settings.Set("noAsk", true);
    // the previous version
    Settings.Set("guard", true);
    string exe = Put(@"guard\app.exe", "good"), kept = Path.Combine(Paths.In("previous"), AppInfo.Name + ".exe");
    Guard.Remember(exe);
    Same("kept", File.ReadAllText(kept), "good");
    Ok("the same one is not put back", !Guard.Swap(exe));
    File.WriteAllText(exe, "bad");
    Ok("put back", Guard.Swap(exe) && File.ReadAllText(exe) == "good" && Guard.Tell() && !Guard.Tell());
    var now = new DateTime(2026, 5, 5, 0, 0, 0, DateTimeKind.Utc);
    Func<int, string> ago = min => now.AddMinutes(-min).Ticks.ToString();
    Ok("three crashes", Guard.Many(new[] { ago(1), ago(2), ago(3) }, now) && !Guard.Many(new[] { ago(1), ago(2), ago(30) }, now)
        && !Guard.Many(new[] { "x", "", ago(1) }, now));
    Settings.Set("guard", false);
    File.WriteAllText(exe, "newer");
    Guard.Remember(exe);
    Same("switched off: not kept", File.ReadAllText(kept), "good");
    Ok("switched off: not returned", !Guard.Return(9));
    Settings.Set("guard", true);
    Same("monitors round", Carry.After(0, 2) + "" + Carry.After(1, 2) + Carry.After(-1, 3) + Carry.After(0, 0), "1000");
  }
  static void Dates() {
    Func<string, string, string, string> one = (id, rel, name) => "{\"appid\":" + id + ",\"name\":\"" + name + "\",\"release\":{" + rel + "}}";
    var l = Releases.Parse("{\"response\":{\"store_items\":[" + string.Join(",",
        one("1", "\"steam_release_date\":1798675200,\"is_coming_soon\":true,\"coming_soon_display\":\"date_year\"", "Year"),
        one("2", "\"steam_release_date\":1789000000,\"is_coming_soon\":true,\"coming_soon_display\":\"date_full\"", "Day"),
        one("3", "\"is_coming_soon\":true,\"coming_soon_display\":\"text_tba\"", "Tba"),
        one("4", "\"steam_release_date\":1785000000", "Out"), one("5", "\"steam_release_date\":1500000000", "Old"),
        one("6", "\"steam_release_date\":1790726400,\"is_coming_soon\":true,\"coming_soon_display\":\"date_quarter\"", "Quarter"), one("7", "", "")) + "]}}");
    var today = new DateTime(2026, 8, 1);
    Same("order", string.Join(",", Releases.Sort(l, today).Select(c => c.Name)), "Day,Quarter,Year,Tba,Out");
    L.Use("en");
    Same("year", Releases.Date(l[0]) + "|" + Releases.Date(l[2]) + "|" + Releases.Date(l[5]), "2026|No date yet|Quarter 3, 2026");
    var c_ = new Coming { Soon = true, Kind = "full", At = today.AddHours(20) };
    Same("today", Releases.Left(c_, today) + "|" + Releases.Left(c_, today.AddDays(-1)) + "|" + Releases.Left(c_, today.AddDays(-9)), "Today|Tomorrow|Days left: 9");
    Same("a broken answer", Releases.Parse("{}").Count, 0);
    Settings.Set("calendar", false);
    Ok("switched off", !Releases.On);
    Settings.Set("calendar", true);
  }
  static void NewEpic() {
    Settings.Set("epicMore", true);
    string root = @"LocalData\com.epicgames.eglv2\";
    Func<string, string, string, string> item = (id, cat, extra) => "\"" + id + "\":{\"item\":{\"id\":\"" + id + "\",\"title\":\"x\",\"developer\":\"Dev\",\"categories\":[{\"path\":\""
        + cat + "\"}],\"keyImages\":[{\"type\":\"DieselGameBoxTall\",\"url\":\"https://cdn1.epicgames.com/" + id + ".jpg\"}]" + extra + "}}";
    Put(root + @"cache\prod\catalog-cache.json", "{\"items\":{" + item("i1", "games", "") + "," + item("i2", "engines", "") + "," + item("i3", "games", ",\"mainGameItem\":{\"id\":\"i1\"}") + "," + item("i4", "games", "") + "}}");
    Func<string, string, string> own = (id, name) => "{\"appId\":{\"namespaceId\":\"ns\",\"itemId\":\"" + id + "\",\"appName\":\"App" + id + "\"},\"title\":\"" + name + "\",\"owned\":true,\"acquisitionDate\":\"2026-01-0" + id[1] + "T00:00:00Z\"}";
    Put(root + @"cache\prod\account\q\library-cache.json", "{\"items\":[" + own("i1", "Crab Quest™") + "," + own("i2", "Engine") + "," + own("i3", "Add-on") + "," + own("i4", "Moon Farm") + "]}");
    Same("owned games", string.Join("|", EpicMore.All().Select(x => x.Name + x.App)), "Crab Questns%3Ai1%3AAppi1|Moon Farmns%3Ai4%3AAppi4");
    string dir = In("EpicNew", "Crab"); Exe(@"EpicNew\Crab\crab.exe");
    Func<string, string, string> line = (app, done) => "{\"artifactId\":\"" + app + "\",\"namespace\":\"ns\",\"itemId\":\"i1\",\"dir\":\"" + Esc(dir) + "\",\"launchExecutable\":\"crab.exe\",\"complete\":" + done + "}";
    Put(root + "installations.jsonl", line("Appi1", "false") + "\nbroken\n" + line("Appi1", "true") + "\n" + line("Gone", "true") + "\n" + line("Gone", "false") + "\n" + line("UE_5", "true"));
    var l = EpicMore.Installed();
    Same("installed", string.Join("|", l.Select(g => g.Id + g.Name + Path.GetFileName(g.Exe))), "epic:Appi1Crab Questcrab.exe");
    Ok("in the store", new EpicStore().Scan().Any(g => g.Id == "epic:Appi1"));
    Ok("a file outside its folder", EpicMore.Installed(line("Appi1", "true").Replace("crab.exe", "../../evil.exe"), EpicMore.All()).Count == 0);
    Same("its picture", EpicMore.Info("i1").Covers.Count + EpicMore.Info("i1").Facts.Developer, "1Dev");
    File.WriteAllBytes(Path.Combine(dir, "data.pak"), new byte[1 << 20]);
    string queue = "{\"operations\":[{\"app_id\":{\"appName\":\"Appi4\"},\"dir\":\"" + Esc(dir) + "\",\"state\":\"Active\",\"kind\":\"Install\",\"expected_bytes\":4194304},{\"app_id\":{\"appName\":\"Appi1\"},\"dir\":\"\",\"state\":\"Queued\",\"kind\":\"Update\",\"expected_bytes\":9}]}";
    var q = EpicMore.Downloads(queue, EpicMore.All());
    Ok("download", q.Count == 2 && q[0].Name == "Moon Farm" && q[0].Epic && !q[0].Paused && q[0].Percent >= 25 && q[0].Percent < 40 && q[1].Paused && q[1].Got == 0);
    Put(root + @"download\queue.json", queue);
    Ok("together with steam", Loads.Now().Count(x => x.Epic) == 2);
    Ok("not installed", EpicMore.Away().Any(x => x.Name == "Moon Farm"));
    Settings.Set("epicMore", false);
    Ok("switched off", EpicMore.Away().Count == 0 && EpicMore.Downloads().Count == 0);
    Settings.Set("epicMore", true);
    Put(root + @"download\queue.json", "oops");
    Same("damaged", EpicMore.Downloads().Count, 0);
    Directory.Delete(In("LocalData", "com.epicgames.eglv2"), true);
    Same("gone", EpicMore.All().Count, 0);
  }
  static void FoundMusic() {
    Same("core", Tunes.Core("Hollow Knight (Original Soundtrack)") + "|" + Tunes.Core("Pokémon: Deluxe Edition"), Text.Norm("hollow knight") + "|" + Text.Norm("pokemon"));
    Func<int, string, string, string, int, string> al = (id, name, by, genre, n) => "{\"collectionId\":" + id + ",\"collectionName\":\"" + name
        + "\",\"artistName\":\"" + by + "\",\"primaryGenreName\":\"" + genre + "\",\"trackCount\":" + n + "}";
    Func<string[], string> res = x => "{\"results\":[" + string.Join(",", x) + "]}";
    string many = res(new[] { al(1, "Deep Hole Piano Covers", "Any", "Classical", 9), al(2, "Deep Hole (Original Soundtrack)", "Maker", "Soundtrack", 20),
        al(3, "Deep Hole", "Rock Band", "Rock", 12), al(4, "Deep Hole, Vol. 2 (Original Soundtrack)", "Maker", "Soundtrack", 30) });
    Same("the right album", Tunes.Album(many, "Deep Hole™".Replace("™", "")), "2");
    Same("silence is better", Tunes.Album(res(new[] { al(3, "Deep Hole", "Rock Band", "Rock", 12), al(5, "Deep Hole Tribute", "X", "Soundtrack", 9) }), "Deep Hole") + Tunes.Album("{}", "Deep Hole"), "");
    Func<int, string, int, string, string> song = (id, name, n, url) => "{\"trackId\":" + id + ",\"trackName\":\"" + name + "\",\"artistName\":\"Maker\",\"trackNumber\":" + n + ",\"previewUrl\":\"" + url + "\"}";
    string good = "https://audio-ssl.itunes.apple.com/a/b.m4a";
    var s = Tunes.Songs(res(new[] { song(1, "Cave", 1, good), song(2, "Main Theme", 5, good), song(3, "Evil", 2, "https://evil.org/apple.com/a.m4a"), song(4, "Rain remix", 3, good) }), "Deep Hole");
    Same("songs", string.Join(",", s.Select(x => x.Name)), "Main Theme,Cave");
    Exe(@"Musical\data\music\long.mp3", 1200); Exe(@"Musical\data\music\click.wav", 5); Exe(@"Musical\data\other\x.mp3", 1200);
    Same("in the game", string.Join(",", Tunes.OfGame(new Game { Id = "folder:mus", Name = "Musical", Dir = In("Musical") }).Select(x => Path.GetFileName(x.Url))), "long.mp3");
    Same("without the internet", Tunes.Find(new Game { Id = "folder:none", Name = "Nobody knows" }).Count, 0);
  }
  static void XboxPad() {
    var b = new byte[78];
    b[0] = 1; b[1] = 255; b[2] = 0; b[3] = 128; b[4] = 255; b[5] = 10; b[6] = 200; b[8] = 0x20 | 2; b[9] = 1 | 0x20; b[10] = 1;
    XPadState s;
    Ok("dualsense by cable", SonyPad.Parse(b, 64, false, out s));
    Same("sticks", s.LX + "," + s.LY + "," + s.RY + "," + s.LT + "," + s.RT, "32767,32767,-32768,10,200");
    Same("buttons", s.Buttons.ToString("X"), (0x1000 | 8 | 0x100 | 0x10 | 0x400).ToString("X"));
    var c = new byte[78];
    c[0] = 0x31; Array.Copy(b, 1, c, 2, 12);
    XPadState s2;
    Ok("dualsense by bluetooth", SonyPad.Parse(c, 78, false, out s2) && s2.Equals(s));
    var d = new byte[78];
    d[0] = 1; d[1] = 255; d[2] = 0; d[3] = 128; d[4] = 255; d[5] = 0x20 | 2; d[6] = 1 | 0x20; d[7] = 1; d[8] = 10; d[9] = 200;
    XPadState s3;
    Ok("dualshock 4 by cable", SonyPad.Parse(d, 64, true, out s3) && s3.Equals(s));
    var e = new byte[78];
    e[0] = 0x11; Array.Copy(d, 1, e, 3, 10);
    Ok("dualshock 4 by bluetooth", SonyPad.Parse(e, 78, true, out s3) && s3.Equals(s));
    Ok("another report", !SonyPad.Parse(new byte[78], 78, false, out s) && !SonyPad.Parse(new byte[] { 1, 2 }, 2, true, out s));
    var rnd = new Random(5);
    for (int k = 0; k < 500; k++) { var r = new byte[rnd.Next(0, 80)]; rnd.NextBytes(r); if (r.Length > 0 && k % 2 == 0) r[0] = new byte[] { 1, 0x31, 0x11 }[k % 3]; SonyPad.Parse(r, r.Length, k % 4 == 0, out s); }
    Same("crc", SonyPad.Crc(Encoding.ASCII.GetBytes("123456789"), 0, 9, 0).ToString("X"), "CBF43926");
    int seq = 0;
    var v = SonyPad.Rumble(false, false, 48, 200, 100, ref seq);
    Same("rumble", v.Length + "," + v[0] + "," + v[1] + "," + v[3] + "," + v[4], "48,2,3,100,200");
    v = SonyPad.Rumble(false, true, 78, 200, 100, ref seq);
    Ok("rumble by bluetooth", v[0] == 0x31 && v[5] == 100 && v[6] == 200 && seq == 1
        && BitConverter.ToUInt32(v, 74) == SonyPad.Crc(new byte[] { 0xA2 }.Concat(v.Take(74)).ToArray(), 0, 75, 0));
    v = SonyPad.Rumble(true, false, 32, 200, 100, ref seq);
    Same("rumble of dualshock 4", v[0] + "," + v[1] + "," + v[4] + "," + v[5], "5,1,100,200");
    Same("report for the driver", AsXbox.Report(3, s2).Length + "," + AsXbox.Report(3, s2)[4], "20,3");
    Same("name for HidHide", AsXbox.Instance(@"\\?\hid#vid_054c&pid_0ce6#8&39&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}"), @"HID\VID_054C&PID_0CE6\8&39&0&0000");
    Same("hidden by the user himself", string.Join("", AsXbox.Free(new List<string> { @"HID\A\1", @"HID\B\2" }, "--dev-hide \"HID\\a\\1\"\r\n")), @"HID\B\2");
    var g = new Game { Id = "folder:x", AsXbox = true };
    Settings.Set("asXbox", true);
    Ok("for one game", AsXbox.For(g) && !AsXbox.For(new Game { Id = "folder:y" }));
    Settings.Set("asXbox", false);
    Ok("switched off", !AsXbox.For(g));
    Settings.Set("asXbox", true);
  }
  static void LastClip() {
    Settings.Set("tubeResume", true);
    Func<int, int, string, Clip> c = (at, len, id) => new Clip { Id = id, Title = "A video", At = at, Len = len };
    const string id_ = "abcdefghi_1";
    Ok("worth", Clips.Worth(c(100, 600, id_)) && !Clips.Worth(c(5, 600, id_)) && !Clips.Worth(c(590, 600, id_)) && !Clips.Worth(c(60, 100, id_)) && !Clips.Worth(c(100, 600, "")) && !Clips.Worth(null));
    Clips.Take(c(100, 600, id_));
    Same("remembered", Clips.Last().Left + Clips.Url(Clips.Last()), "8https://www.youtube.com/watch?v=" + id_ + "&t=97s");
    var ad = c(5, 15, id_); ad.Ad = true;
    Clips.Take(ad);
    Ok("an advertisement changes nothing", Clips.Last() != null);
    Settings.Set("tubeResume", false);
    Ok("switched off", Clips.Last() == null);
    Settings.Set("tubeResume", true);
    Clips.Take(c(595, 600, id_));
    Ok("watched to the end", Clips.Last() == null);
    Ok("a strange answer", Clips.Read("x{") == null && Clips.Read(null) == null && Clips.Read("{\"id\":\"../../../../a\"}").Id == "");
    var r = Clips.Read("{\"id\":\"" + id_ + "\",\"at\":12,\"len\":300,\"title\":\" A  b \",\"by\":\"Me\",\"ad\":true,\"small\":true}");
    Same("answer", r.Id + r.At + r.Len + r.Title + r.By + r.Ad + r.Small, id_ + "12300A bMeTrueTrue");
  }
  static void SaveCopies() {
    string docs = In("Docs"), at = In("Docs", "Studio", "My Quest");
    Saves.Places = new[] { docs, In("Local") };
    Directory.CreateDirectory(In("Local"));
    string one = Put(@"Docs\Studio\My Quest\slot1.sav", "first");
    Put(@"Docs\Studio\My Quest\logs\a.log", "x");
    Put(@"Docs\Studio\Other\slot1.sav", "not mine");
    var g = new Game { Id = "folder:q", Name = "My Quest!", Store = "folder" };
    Same("found by name", string.Join("|", Saves.Find(g)), at);
    Same("unknown game", Saves.Find(new Game { Id = "u", Name = "Unknown" }).Count, 0);
    foreach (string d in new[] { docs, box, @"C:\", @"C:\Windows\System32", Paths.Data, "",
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })
      Ok("not allowed: " + d, !Saves.Allowed(d));
    Ok("allowed", Saves.Allowed(at));
    Same("copy", Saves.Copy(g, false), "saves.done");
    var c = Saves.Of(g);
    Same("one copy without logs", c.Count + " " + c[0].Files + " " + c[0].Size, "1 1 5");
    Same("no change, no copy", Saves.Copy(g, false), "saves.same");
    System.Threading.Thread.Sleep(1100);
    File.WriteAllText(one, "second!");
    File.SetAttributes(one, FileAttributes.ReadOnly);
    Put(@"Docs\Studio\My Quest\slot2.sav", "new");
    Same("return", Saves.Restore(g, c[0]), "saves.restored");
    Same("the old text is back", File.ReadAllText(one), "first");
    Ok("a newer slot stays", File.Exists(Path.Combine(at, "slot2.sav")));
    c = Saves.Of(g);
    Same("the present saves were kept too", c.Count, 2);
    Same("and are complete", File.ReadAllText(Path.Combine(c[0].Dir, "0", "slot1.sav")), "second!");
    Same("another game is untouched", File.ReadAllText(In(@"Docs\Studio\Other\slot1.sav")), "not mine");
    for (int k = 0; k < 6; k++) {
      string old = Path.Combine(Path.GetDirectoryName(c[0].Dir), "2020-01-0" + (k + 1) + " 10-00-00");
      Directory.CreateDirectory(old);
      File.WriteAllText(Path.Combine(old, "info.json"), "{\"files\":1}");
    }
    System.Threading.Thread.Sleep(1100);
    Saves.Copy(g, true);
    Same("five copies are kept", Saves.Of(g).Count, 5);
    Ok("the newest stay", Saves.Of(g).Take(3).All(x => x.When.Year > 2020));
    Saves.Choose(g, In("Docs", "Studio", "Other"));
    Same("chosen by hand", Saves.Find(g)[0], In("Docs", "Studio", "Other"));
    Saves.Choose(g, docs);
    Same("a shared folder is refused", Saves.Find(g).Count, 0);
  }
  static void Safety() {
    foreach (string u in new[] { "steam://rungameid/5", "com.epicgames.launcher://apps/x", "https://a.b" })
      Ok("allowed " + u, Runner.GoodUri(u));
    foreach (string u in new[] { "file:///c:/x.exe", "javascript:alert(1)", "ms-settings:", "cmd /c x", "", null, "xsteam://1" })
      Ok("refused " + u, !Runner.GoodUri(u));
    Ok("only steam servers", !Online.Steamy("https://steamstatic.com.evil.org/a.jpg")
        && !Online.Steamy("https://a.steamstatic.com/../x") && Online.Steamy("https://a.b.steamstatic.com/x_1.jpg?t=5"));
    Ok("file names", Paths.Safe("folder:c:\\a\\..\\b?*") == "folder_c__a_.._b__" && Paths.Safe(new string('x', 300)).Length < 100
        && Paths.Safe("..") == "_");
    string arg = Tube.Args(@"C:\d a\browser", Tube.Home, 1, 2);
    Ok("browser arguments", arg.Contains("--user-data-dir=\"C:\\d a\\browser\"")
        && arg.StartsWith("--app=https://www.youtube.com/"));
    bool off = false;
    try {
      Net.Off = false; Settings.Set("online", false); Net.Bytes("https://example.com");
    } catch (System.Net.WebException) { off = true; } finally { Net.Off = true; Settings.Set("online", true); }
    Ok("the internet switch really works", off);
  }
  static void Themes() {
    Func<System.Windows.Media.Color, double> lum = c => {
      Func<byte, double> f = v => { double x = v / 255.0; return x <= .03928 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); };
      return .2126 * f(c.R) + .7152 * f(c.G) + .0722 * f(c.B);
    };
    Func<System.Windows.Media.Color, System.Windows.Media.Color, double> con = (a, b) => {
      double x = lum(a), y = lum(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    };
    foreach (var t in Theme.All) {
      Ok(t.Id + " text is readable", con(t.Ink, t.Bg) > 7 && con(t.Ink, t.Panel) > 7 && con(t.Ink, t.Hover) > 4.5);
      Ok(t.Id + " muted text is readable: " + con(t.Dim, t.Panel).ToString("0.0"), con(t.Dim, t.Bg) > 4.5
          && con(t.Dim, t.Panel) > 4.5);
      Ok(t.Id + " has a name", Theme.NameOf(t) != "theme." + t.Id);
    }
    var own = Theme.FromJson("{\"name\":\"Mine\",\"background\":\"#102030\",\"accent\":\"red\"}", "f");
    Same("own theme", own.Name + own.Bg, "Mine#FF102030");
    Same("wrong colour is ignored", own.Accent, Theme.All[0].Accent);
    Same("not a theme", Theme.FromJson("5", "f"), null);
    foreach (var t in Theme.All) Ok(t.Id + " may be shared", ThemeFile.Readable(t));

    // Sharing: from the screen into a file and back
    string dir = Paths.In("shared");
    Directory.CreateDirectory(dir);
    Settings.Set("theme", "ocean");
    Settings.Set("accent", "#FF6B81");
    string one = ThemeFile.Save(dir, "Night \u202E\"sea\"\n"), two = ThemeFile.Save(dir, "Night \"sea\"");
    Ok("nothing is written over", one != two && File.Exists(one) && File.Exists(two));
    Same("built-in themes stay as they are", Theme.All.First(x => x.Id == "ocean").Accent, Theme.C("#4DB5FF"));
    ThemeSet got;
    Same("a theme from a file", ThemeFile.Add(one, out got), null);
    Same("name and colours", got.Name + got.Bg + got.Ink + got.Accent, "Night \"sea\"#FF081420#FFEDF5FB#FFFF6B81");
    string first = got.Id;
    Ok("it is in the list", Theme.All.Any(x => x.Id == first));
    Same("the same again", ThemeFile.Add(two, out got) + got.Id, first);
    Same("one theme in the list", Theme.All.Count(x => x.Id.StartsWith("file:")), 1);
    Action<string, string, string> bad = (what, text, want) => {
      string f = Path.Combine(dir, "bad.json");
      File.WriteAllText(f, text);
      Same(what, ThemeFile.Add(f, out got), want);
    };
    bad("broken file", "{ \"name\": ", "themes.wrong");
    bad("empty file", "", "themes.wrong");
    bad("a list", "[1,2]", "themes.wrong");
    bad("another program", "{\"name\":\"x\",\"version\":\"1\"}", "themes.wrong");
    bad("too large", new string(' ', 70000) + "{}", "themes.wrong");
    bad("white on white", "{\"background\":\"#FFFFFF\",\"text\":\"#FFFFF0\",\"panel\":\"#FFFFFF\"}", "themes.unreadable");
    Same("no such file", ThemeFile.Add(Path.Combine(dir, "none.json"), out got), "themes.wrong");
    Same("still one", Theme.All.Count(x => x.Id.StartsWith("file:")), 1);
    bad("a path as a name", "{\"name\":\"..\\\\..\\\\evil\",\"background\":\"#102030\",\"text\":\"#FFFFFF\",\"run\":\"calc.exe\"}", null);
    string at = Paths.In("themes", got.Id.Substring(5) + ".json");
    Ok("it stays in its folder", File.Exists(at) && got.Id.IndexOfAny(new[] { '\\', '/' }) < 0);
    Ok("nothing else is kept", !File.ReadAllText(at).Contains("calc"));
    Same("a long name", ThemeFile.Name(new string('a', 39) + "\U0001F600bc").Length, 39);
    Settings.Set("accent", "");
    Settings.Set("theme", "graphite");
    Directory.Delete(Paths.In("themes"), true);
    Directory.Delete(dir, true);
  }
  static void VolumeButtons() {
    var t = new DateTime(2026, 1, 1);
    Func<int, DateTime> ms = n => t.AddMilliseconds(n);
    var r = new KnobReader();
    Same("nothing is held", r.Feed(false, Act.Up, ms(0)), Act.None);
    Same("pressed before the button", r.Feed(true, Act.Up, ms(20)), Act.None);
    Same("released", r.Feed(true, Act.None, ms(40)), Act.None);
    Same("one step", r.Feed(true, Act.Up, ms(60)), Act.Up);
    Same("not at once again", r.Feed(true, Act.Up, ms(300)), Act.None);
    Same("held: again", r.Feed(true, Act.Up, ms(420)), Act.Up);
    int steps = 0;
    for (int k = 440; k < 1440; k += 20) if (r.Feed(true, Act.Up, ms(k)) == Act.Up) steps++;
    Ok("about 12 steps a second: " + steps, steps >= 11 && steps <= 15);
    Same("another way", r.Feed(true, Act.Left, ms(1450)), Act.Left);
    Same("let go", r.Feed(false, Act.Left, ms(1460)), Act.None);
    r.Feed(true, Act.None, ms(2000));
    Ok("the levels are shown a little later", !r.Rests(ms(2100)) && r.Rests(ms(2300)));
    Func<Btn, string, bool, bool> on = (b, how, mic) => Knob.Holds(new PadState { B = b }, how, mic);
    Ok("microphone button", on(Btn.Mic, "auto", true) && !on(Btn.Select, "auto", true));
    Ok("a pad without it", on(Btn.Select, "auto", false) && !on(Btn.Start, "auto", false));
    Ok("chosen by hand", on(Btn.Select, "Select", true) && on(Btn.R3, "R3", true) && !on(Btn.Mic, "R3", true));
    Same("d-pad", string.Join(",", new[] { Btn.Up, Btn.Down | Btn.South, Btn.Left, Btn.Right, Btn.South }.Select(Knob.Way)),
        "Up,Down,Left,Right,None");
    Same("brightness", Light.Percent(0, 50, 100) + "|" + Light.Percent(20, 20, 220) + "|" + Light.Percent(0, 5, 0) + "|"
        + Light.Percent(10, 5, 20), "50|0|-1|0");
    int bat = -1;
    bool ch = false;
    PadState s;
    foreach (int size in new[] { 10, 64, 78 }) {
      var b = new byte[size];
      b[0] = (byte)(size == 78 ? 0x31 : 1);
      b[size == 78 ? 9 : size == 64 ? 8 : 5] = 8;
      b[size == 78 ? 11 : size == 64 ? 10 : 7] = 4;
      Pads.FromSony(b, size, false, out s, ref bat, ref ch);
      Same("dualsense, report of " + size, s.B, size == 10 ? Btn.None : Btn.Mic);
    }
    var d = new byte[64];
    d[0] = 1;
    d[5] = 8;
    d[7] = 4;
    Pads.FromSony(d, 64, true, out s, ref bat, ref ch);
    Same("dualshock 4 has none", s.B, Btn.None);
    var face = KnobBar.Face();
    KnobBar.Levels(-1, 140);
    KnobBar.Levels(35, 0);
    face.Measure(new Size(1000, 1000));
    Ok("the bar has a size: " + face.DesiredSize, face.DesiredSize.Width > 300 && face.DesiredSize.Height > 60);
  }

  // Opens every page and presses random buttons: nothing may throw
  static IEnumerable<T> Inner<T>(DependencyObject o) where T : DependencyObject {
    for (int k = 0; k < VisualTreeHelper.GetChildrenCount(o); k++) {
      var c = VisualTreeHelper.GetChild(o, k);
      if (c is T) yield return (T)c;
      foreach (var x in Inner<T>(c)) yield return x;
    }
  }
  static void Pages_(int presses, int seed) {
    new Application();
    Settings.Set("firstRun", false);
    Settings.Set("youtube", true);
    Settings.Set("gifts", true);
    Settings.Set("saves", true);
    Settings.Set("accent", "game");
    var w = new Win();
    w.Content = null;
    Action lay = () => {
      w.Root.Measure(new Size(w.W, Win.H)); w.Root.Arrange(new Rect(0, 0, w.W, Win.H)); w.Root.UpdateLayout(); Pump();
    };
    w.Rest_();
    Ok("the clock is there", w.Resting);
    w.Do(Act.None);
    w.Show(Popup.Ask("a", "b", "c", () => { }));
    Ok("a question takes it away", !w.Resting && w.Pop != null);
    w.ClosePop();
    // The question before a game
    var look = Ready.Look;
    int went = 0;
    var careful = new Game { Id = "test:ready", Name = "Ready" };
    Ready.Look = x => new List<Ready.Fact>();
    Ok("nothing is wrong", !Ready.Asks(w, careful, () => went++) && w.Pop == null);
    Ready.Look = x => new List<Ready.Fact> { new Ready.Fact { Kind = "room", Text = "Little" } };
    Ok("something is wrong", Ready.Asks(w, careful, () => went++) && w.Pop != null && went == 0 && w.Pop.Items.Count == 3);
    w.Do(Act.Ok);
    Ok("the answer starts it", went == 1 && w.Pop == null);
    Ok("asked again", Ready.Asks(w, careful, () => went++));
    w.Do(Act.Back);
    Ok("not now", went == 1 && w.Pop == null);
    Settings.Set("readyCheck", false);
    Ok("no questions at all", !Ready.Asks(w, careful, () => went++));
    Settings.Set("readyCheck", true);
    Ready.Look = x => { throw new InvalidOperationException("broken"); };
    Ok("a broken check does not stop the game", !Ready.Asks(w, careful, () => went++));
    Ready.Look = look;
    Room.Install(w, new Game { Name = "Far", SteamId = "1", Uri = "steam://install/1" });
    Ok("room before installing", w.Pop != null && w.Pop.Items.Count == 3);
    w.ClosePop();
    // Every page and menu has words for a screen reader, without signs of the icon font
    var said = new List<string>();
    var tell = Voice.Out;
    Voice.Out = (a, s) => said.Add(s);
    Settings.Set("voice", true);
    Voice.Forget();
    Func<Act, string> after = a => { said.Clear(); w.Do(a); return string.Join(" / ", said); };
    lay();
    w.GoTab("home");
    string firstWords = after(Act.None);
    if (Library.Games().Count == 0) {      // other parts may have left some
      Ok("voice: a home page without games: " + firstWords, firstWords.Contains(L.T("empty.title")) && firstWords.EndsWith(L.T("folders.add")));
      Same("voice: its next button", after(Act.Right), L.T("quick.scan"));
    }
    Settings.Set("demo", true);
    w.GoTab("home");
    Voice.Forget();
    firstWords = after(Act.None);
    Ok("voice: the page and the game: " + firstWords, firstWords.StartsWith(L.T("tab.home") + ", "));
    Ok("voice: the next game", after(Act.Right) != "" && !after(Act.Left).Contains(L.T("tab.home")));
    Same("voice: nothing new", after(Act.None), "");
    foreach (string tab in w.TabIds) {
      w.GoTab(tab);
      Voice.Forget();
      Ok("voice: tab " + tab, after(Act.None) != "");
    }
    for (int k = 0; k < Setup.Pages.Length; k++) {
      w.Push(new Setup(w, k, 0));
      Voice.Forget();
      string all = after(Act.None);
      for (int j = 0; j < 12; j++) all += after(j == 0 ? Act.Right : Act.Down);
      Ok("voice: settings " + Setup.Pages[k] + ": " + all, all.Contains(L.T("settings")) && all.Length > 40 && !Regex.IsMatch(all, @"[\uE000-\uF8FF]"));
      w.Do(Act.Back); w.Do(Act.Back);
    }
    w.Show(Popup.Ask("Question", "Text", "Yes", () => { }));
    Ok("voice: a question " + said.Last(), said.Last().StartsWith("Question, Text, "));
    w.ClosePop();
    Same("voice: words of a button", Voice.Words(Ui.Pill("\uE768", "Play", 20)), "Play");
    Voice.Out = tell;
    Settings.Set("demo", false);      // the voice stays on: the random presses below check it too
    w.GoTab("home");
    Same("the answer as a whole", Net.Read(new MemoryStream(new byte[70000]), 70000).Length, 70000);
    string big = "";
    try { Net.Read(new MemoryStream(new byte[70001]), 70000); } catch (InvalidDataException e) { big = e.Message; }
    Same("never more than expected", big, "too big");
    Ok("Explorer of Windows", File.Exists(Runner.Explorer) && Path.IsPathRooted(Runner.Explorer));
    // Settings: the main lines first, all of them with one press, changed ones never hide
    Func<Setup> open = () => { w.GoTab("home"); w.Push(new Setup(w, 0, 0)); Pump(); return (Setup)w.TopScreen; };
    var main = open().Lines;
    Ok("main settings: " + main.Count, main.Count >= 5 && main.Count <= 9 && main.Contains(L.T("set.language")) && !main.Contains(L.T("set.clock24")) && main.Last() == L.T("set.more"));
    Settings.Set("clock24", false);
    Ok("a changed one is there", open().Lines.Contains(L.T("set.clock24")));
    Settings.Clear("clock24");
    var sp = open();
    w.Do(Act.Right);
    for (int k = 0; k < 20; k++) w.Do(Act.Down);
    Same("the last line opens the rest", sp.Chosen, L.T("set.more"));
    w.Do(Act.Ok); Pump();
    Ok("all settings: " + sp.Lines.Count + ", " + sp.Chosen, Settings.Bool("allSettings") && sp.Lines.Count > main.Count + 8 && sp.Chosen == L.T("set.onLaunch"));
    for (int k = 0; k < 40; k++) w.Do(Act.Down);
    Same("and back", sp.Chosen, L.T("set.less"));
    w.Do(Act.Ok); Pump();
    Ok("only the main ones", !Settings.Bool("allSettings") && sp.Lines.SequenceEqual(main) && sp.Chosen == L.T("set.more"));
    foreach (bool all in new[] { false, true }) for (int k = 0; k < Setup.Pages.Length; k++) {
      Settings.Set("allSettings", all);
      w.GoTab("home"); w.Push(new Setup(w, k, 0)); Pump();
      int got = ((Setup)w.TopScreen).Lines.Count;
      Ok(Setup.Pages[k] + (all ? " all " : " main ") + got, got > 1 && (all || got <= 16));
    }
    w.GoTab("home");
    // Settings: search, and one line back to what it was
    w.Push(new Setup(w, 0, 0, "trailer"));
    Pump();
    Ok("found in other pages: " + ((Setup)w.TopScreen).Chosen, ((Setup)w.TopScreen).Chosen != "" && ((Setup)w.TopScreen).Sought == "trailer");
    w.Do(Act.Back);
    Ok("back to all settings", w.TopScreen is Setup && ((Setup)w.TopScreen).Sought == "");
    w.Do(Act.Back);
    w.Push(new Setup(w, 0, 0, L.T("set.clock24")));
    Pump();
    w.Do(Act.Ok);
    Pump();
    Ok("changed in the found line", !Settings.Bool("clock24") && ((Setup)w.TopScreen).Chosen == L.T("set.clock24"));
    w.Do(Act.Menu);
    Pump();
    Ok("as it was", Settings.Bool("clock24") && ((Setup)w.TopScreen).Chosen == L.T("set.clock24"));
    w.Do(Act.Back); w.Do(Act.Back);
    w.GoTab("home");
    // A theme from a file: used at once, the message has a way back. The same after removing it
    string theirs = Paths.In("theirs.json");
    File.WriteAllText(theirs, "{\"name\":\"Their theme\",\"background\":\"#102030\",\"text\":\"#FFFFFF\"}");
    Settings.Set("accent", "#FFC857");
    w.Push(new Setup(w, Array.IndexOf(Setup.Pages, "look"), 5));
    Pump();
    ThemeFile.Open(w, theirs);
    Pump();
    Ok("the new theme is used", ThemeFile.Own && Settings.Str("accent") == "" && Theme.BgColor == Theme.C("#102030") && w.TopScreen is Setup);
    w.Do(Act.Menu);
    Pump();
    Same("and taken back", Settings.Str("theme") + Settings.Str("accent"), "graphite#FFC857");
    ThemeFile.Open(w, theirs);
    Pump();
    string mineId = Settings.Str("theme");
    ThemeFile.Remove(w);
    Pump();
    Ok("removed", !ThemeFile.Own && Theme.All.All(x => x.Id != mineId));
    w.Do(Act.Menu);
    Pump();
    Ok("the removed theme is back", Settings.Str("theme") == mineId && ThemeFile.Own);
    ThemeFile.Remove(w);
    Settings.Set("accent", "");
    File.Delete(theirs);
    Pump();
    w.GoTab("home");
    // The home page: the wheel walks along the row and opens nothing, up leads to the menu at the top
    Settings.Set("demo", true);
    w.GoTab("home");
    Voice.Forget();
    string one1 = w.TopScreen.Voice;
    w.TopScreen.Wheel(1);
    Ok("the wheel up opens nothing", w.TopScreen is Home && w.TopScreen.Voice == one1);
    w.TopScreen.Wheel(-1);
    Ok("the wheel down: the next game", w.TopScreen is Home && w.TopScreen.Voice != one1);
    w.TopScreen.Wheel(1);
    Same("the wheel up: back", w.TopScreen.Voice, one1);
    w.Do(Act.Up);
    Ok("up: the menu at the top", w.OnTop && w.TopScreen is Home && w.TopVoice == L.T("tab.home"));
    w.Do(Act.Right);
    Same("the next tab", w.TopVoice, L.T("tab.games"));
    w.Do(Act.Down);
    Ok("down: the games again", !w.OnTop && w.TopScreen.Voice == one1);
    w.Do(Act.Up); w.Do(Act.Right); w.Do(Act.Ok);
    Ok("a tab was chosen", !w.OnTop && w.TopScreen is GameGrid);
    w.Do(Act.Up); w.Do(Act.Up);
    Ok("from the list of games too", w.OnTop);
    for (int k = 0; k < 20; k++) w.Do(Act.Right);
    Same("the last button", w.TopVoice, L.T("quick.exit"));
    w.Do(Act.Ok);
    Ok("it opens its menu", w.Pop != null && !w.OnTop);
    w.ClosePop();
    w.GoTab("home");
    w.Do(Act.Ok);
    Ok("the page of a game", w.TopScreen is GamePage);
    var under = (UIElement)VisualTreeHelper.GetChild(w.TopScreen, 0);
    Action<RoutedEvent> mouse = ev => under.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = ev });
    mouse(UIElement.MouseLeftButtonUpEvent);
    Ok("the end of a double click closes nothing", w.TopScreen is GamePage);
    mouse(UIElement.MouseLeftButtonDownEvent);
    mouse(UIElement.MouseLeftButtonUpEvent);
    Ok("a click beside everything closes the page", w.TopScreen is Home);
    Win.Notches(-1); Win.Notches(1);
    Same("a notch of the wheel", Win.Notches(119) + "|" + Win.Notches(-120) + "|" + Win.Notches(-240), "1|-1|-2");
    int parts = 0;
    for (int k = 0; k < 24; k++) parts += Win.Notches(10);
    Same("a touchpad: many small parts", parts, 2);
    Settings.Set("demo", false);

    // The first start
    Func<Wizard> wz = () => (Wizard)w.TopScreen;
    string lang0 = Settings.Str("language");
    Settings.Set("language", "");
    Settings.Set("firstRun", true);
    w.Rebuild();
    Pump();
    Ok("first in English: " + wz().Heading, wz().Heading.StartsWith("Choose your language"));
    int ru = L.List.FindIndex(l => l.Key == "ru");
    for (int k = 0; k < 9; k++) { w.Do(Act.Left); w.Do(Act.Up); }
    for (int k = 0; k < ru / 3; k++) w.Do(Act.Down);
    for (int k = 0; k < ru % 3; k++) w.Do(Act.Right);
    w.Do(Act.Ok);
    Ok("the language changes, the page stays: " + wz().Heading, L.Code == "ru" && wz().Step == 0 && wz().Heading.StartsWith("Выберите язык"));
    w.Do(Act.Ok);
    Same("the second press goes on", wz().Step, 1);
    w.Do(Act.Right);
    w.Do(Act.Ok);
    Pump();
    Ok("the look changes, the page stays", wz().Step == 1 && wz().Sel == 1 && Settings.Str("theme") == "black");
    for (int k = 0; k < 5; k++) w.Do(Act.Down);
    Same("down to the button", wz().Sel, -1);
    w.Do(Act.Ok);
    w.Do(Act.Up); w.Do(Act.Up); w.Do(Act.Up); w.Do(Act.Up);
    w.Do(Act.Down); w.Do(Act.Down); w.Do(Act.Ok);
    Same("chosen, but still here", wz().Step, 2);
    w.Do(Act.Down); w.Do(Act.Ok);
    Pump();
    Ok("the light preset", Settings.Preset == "low" && wz().Step == 3);
    w.Do(Act.Ok);
    Same("the controller", wz().Step, 4);
    w.Do(Act.Ok);
    w.Do(Act.Back);
    Same("back", wz().Step, 4);
    w.Do(Act.Ok); w.Do(Act.Ok);
    Pump();
    Ok("finished", !Settings.Bool("firstRun") && w.TopScreen is Home);
    Settings.Preset = "full";
    Settings.Set("theme", "graphite");
    Settings.Set("language", lang0);
    L.Use("en");
    Pump();
    w.GoTab("home");
    Func<string, string, PadInfo> pi = (n, kind) => new PadInfo { Key = n, Name = n, Kind = kind };
    Same("an unknown controller", XPad.Pick(new List<PadInfo> { pi("DualSense", "ps"), pi("Controller 12340001", "generic") }).Name, "Controller 12340001");
    Same("an xbox one is there already", XPad.Pick(new List<PadInfo> { pi("x", "xbox"), pi("y", "generic") }), null);
    Same("a wheel", XPad.Pick(new List<PadInfo> { pi("Racing Wheel", "generic") }), null);
    Ok("asked once", !XPad.Asked("a1") && XPad.Asked("a1") && !XPad.Asked("a2"));
    // The side button of the mouse goes back, and only wakes when the clock is there
    Action<MouseButton> side = b => w.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, b) { RoutedEvent = UIElement.MouseUpEvent });
    w.Push(new Setup(w, 0, 0));
    w.Rest_();
    side(MouseButton.XButton1);
    Ok("the side button wakes", !w.Resting && w.TopScreen is Setup);
    side(MouseButton.XButton2);
    Ok("the other one does nothing", w.TopScreen is Setup);
    side(MouseButton.XButton1);
    Ok("the side button goes back", !(w.TopScreen is Setup));
    // Typing with a controller. The first layout sets the size of the window and builds everything again
    lay();
    foreach (string lang in new[] { "en", "de", "uk", "ru", "fr", "pt" }) {
      Settings.Set("language", lang);
      Pump();
      string got = null;
      w.PadMode = true;
      w.Show(Popup.Input("a", "ab", s => got = s));
      lay();
      // Opened with the mouse: small at first, then with the letters, always in the middle
      Func<Rect> place = () => {
        var e = Inner<System.Windows.Controls.Border>(w.Pop).First(x => x.Width == 760);
        return e.TransformToAncestor(w.Root).TransformBounds(new Rect(e.RenderSize));
      };
      Same("hints with a controller", w.Pop.Hints.Length, 4);
      w.PadMode = false;
      Same("hints with a keyboard", string.Join(",", w.Pop.Hints), "Ok|hint.done,Back|hint.cancel");
      w.PadMode = true;
      Rect large = place();
      w.Pop.Board(false);
      lay();
      Rect small = place();
      Ok("small " + lang + " " + small, small.Height < large.Height - 150 && Math.Abs(small.Top + small.Height / 2 - 440) < 3 && small.Top > 20);
      w.Pop.Board(true);
      lay();
      Ok("large again " + lang + " " + large, place() == large && large.Bottom < 890 && large.Top >= 20);
      Func<string, bool> hit = text => {
        if (w.Pop == null) { Ok("the panel is gone before " + text + " " + lang, false); return false; }
        var b = Inner<System.Windows.Controls.Border>(w.Pop).FirstOrDefault(x => x.Tag is Action && Inner<System.Windows.Controls.TextBlock>(x).Any(t => t.Text == text));
        if (b != null) ((Action)b.Tag)();
        lay();
        return b != null;
      };
      string first = lang == "uk" ? "ї" : lang == "ru" ? "ё" : "q", second = lang == "de" ? "ß" : lang == "fr" ? "ç" : lang == "pt" ? "ã"
          : lang == "en" ? "_" : "ю";
      Ok("letters " + lang, hit("⇧") && !hit(first) && hit(first.ToUpperInvariant()) && hit(first) && hit(second));
      Ok("the other alphabet " + lang, hit("АБВ") == false && hit("ABC") == (lang == "ru" || lang == "uk"));
      if (lang == "ru" || lang == "uk") Ok("latin " + lang, hit("z") && hit("⌫"));
      var box_ = Inner<System.Windows.Controls.TextBox>(w.Pop).First();
      box_.CaretIndex = 1;
      Ok("in the middle " + lang, hit("7") && hit("8") && hit("⌫"));
      Ok("done " + lang, hit(L.T("done")));
      Same("typed " + lang, got, "a7b" + first.ToUpperInvariant() + first + second);
      Ok("closed", w.Pop == null);
    }
    w.PadMode = false;
    Settings.Set("language", "en");
    Pump();
    // The chosen button stays chosen when others appear beside it
    Settings.Set("demo", true);
    Pump();
    var one = Library.All.First();
    w.OpenGame(one);
    lay();
    var gp = (GamePage)w.TopScreen;
    w.Do(Act.Right);
    Same("favourite is chosen", gp.Chosen, "fav");
    var was_ = Runner.Now;
    Runner.Now = one;
    gp.Fresh();
    lay();
    Same("the game has started: still favourite, not close", ((GamePage)w.TopScreen).Chosen, "fav");
    w.Do(Act.Left);
    Same("close is beside it", gp.Chosen, "close");
    Runner.Now = was_;
    // Everything was loaded beforehand: the page must not call off its own request for the screenshots
    string kept = Path.Combine(Paths.Cache, "web"); Directory.CreateDirectory(kept);
    File.WriteAllText(Path.Combine(kept, "app_987650_" + L.Steam + ".json"),
        "{\"987650\":{\"success\":true,\"data\":{\"short_description\":\"Text\",\"screenshots\":[{\"path_full\":\"https://shared.akamai.steamstatic.com/a/ss_1.1920x1080.jpg\"}]}}}");
    var known_ = new Game { Id = "manual:known", Name = "Known", Store = "manual", SteamId = "987650", Exe = @"C:\No\known.exe" };
    Loader.Last = null;
    w.OpenGame(known_);
    lay();
    Ok("screenshots loaded beforehand are asked for", Online.Peek(known_) != null && Online.Peek(known_).Shots.Count == 1 && Loader.Last != null);
    Ok("and the request is still wanted", Loader.Last != null && Loader.Last());
    w.Back_();
    lay();
    gp = (GamePage)w.TopScreen;
    gp.Fresh();
    lay();
    Same("the game has ended: back to the first one", gp.Chosen, "play");
    w.Do(Act.Back);
    // The chosen line of a list stays chosen
    var names = new[] { "Ann", "Bob", "Carl" };
    var page_ = new ListPage(w, "Friends", "", 0, () => new Sheet { Lines = names.Select(n => new Line { Title = n }).ToList() });
    w.Push(page_);
    lay();
    w.Do(Act.Down);
    Same("the second friend", page_.Chosen, "Bob");
    names = new[] { "Dora", "Eve", "Bob", "Ann" };
    page_.Again();
    Same("still the same friend", page_.Chosen, "Bob");
    names = new[] { "Dora", "Eve", "Ann" };
    page_.Again();
    Same("gone: the same place", page_.Chosen, "Ann");
    names = new[] { "Dora" };
    page_.Again();
    Same("a short list", page_.Chosen, "Dora");
    w.Do(Act.Back);
    // The grid stays where the wheel has left it, and follows the arrows again
    Settings.Set("tile", "large");
    Settings.Set("demo", false);
    var many = Enumerable.Range(0, 30).Select(n => Library.AddFile(Exe(@"Many\Game" + n + ".exe"), false)).ToList();
    w.GoTab("games");
    lay();
    var gg = (GameGrid)w.TopScreen;
    w.Do(Act.PageUp);
    gg.Wheel(-3);
    double left = gg.Scroll;
    gg.Fresh();
    lay();
    Ok("the wheel moves the grid", left > 0);
    Same("a new list keeps the place", gg.Scroll, left);
    w.Do(Act.Right);
    Same("the arrows return to the chosen game", gg.Scroll, 0.0);
    foreach (var m in many) Library.RemoveManual(m);
    Settings.Set("tile", "medium");
    Settings.Set("demo", true);
    Pump();
    // A finger pulls the page and presses nothing
    Settings.Set("allSettings", true);
    lay();
    Action<double, double> pull = (x, y) => { w.Press(new Point(800, 500)); for (int k = 1; k <= 10; k++) w.Drag(new Point(800 + x * k / 10, 500 + y * k / 10)); };
    w.Push(new Setup(w, 2, 0));
    lay();
    var roll = Inner<System.Windows.Controls.ScrollViewer>(w.TopScreen).First();
    pull(0, -300);
    lay();
    Ok("off: the page stays, nothing is pressed", roll.VerticalOffset == 0 && w.Release());
    Settings.Set("touch", true);
    w.GoTab("home");
    w.Push(new Setup(w, 2, 0));
    lay();
    roll = Inner<System.Windows.Controls.ScrollViewer>(w.TopScreen).First();
    pull(0, -300);
    lay();
    Ok("on: the page follows", roll.VerticalOffset > 100 && w.Release());
    pull(0, 400);
    lay();
    Ok("and back", roll.VerticalOffset == 0 && w.Release());
    pull(10, 12);
    Ok("a tap", !w.Release());
    foreach (string page in new[] { "home", "games", "apps", "youtube" }) {
      w.GoTab(page);
      lay();
      foreach (var to in new[] { new Point(-900, 0), new Point(900, 0), new Point(0, -900), new Point(0, 900), new Point(-500, 480) }) {
        pull(to.X, to.Y);
        lay();
        Ok("pull " + page, w.Release() && w.Tab == page && !w.Resting && w.Pop == null);
      }
      w.Do(Act.Menu);
      lay();
      if (w.Pop != null) { pull(0, -300); Ok("a menu stays open", w.Release() && w.Pop != null); w.ClosePop(); }
    }
    w.GoTab("home");
    string log = Paths.In("log.txt");
    Func<string> errors = () => {
      if (!File.Exists(log)) return "";
      string t = string.Join("\n", File.ReadAllLines(log).Where(x => x.Contains("ERROR action") || x.Contains("ERROR ui")
          || x.StartsWith("   ")).Take(8));
      return t;
    };
    File.Delete(log);
    var rnd = new Random(seed);
    var acts = Enum.GetValues(typeof(Act)).Cast<Act>().Where(x => x != Act.None).ToArray();
    int seen = 0;
    var kinds = new HashSet<string>();
    Test.NoDialogs = true;
    foreach (bool demo in new[] { true, false }) foreach (double width in new[] { 1600.0, 1200, 2500 }) {
      Settings.Set("demo", demo);
      Pump();
      w.SetWidth(width);
      lay();
      for (int k = 0; k < presses / 6; k++) {
        var a = acts[rnd.Next(acts.Length)];
        if (rnd.Next(3) == 0) a = Act.Ok;
        if (Settings.Bool("firstRun") && rnd.Next(4) == 0) a = Act.Ok;
        w.Do(a);
        if (k % 7 == 0) {
          w.Press(new Point(rnd.Next(1600), rnd.Next(900)));
          for (int n = 0; n < 3; n++) w.Drag(new Point(rnd.Next(1600), rnd.Next(900)));
          w.Release();
        }
        if (w.TopScreen != null) kinds.Add(w.TopScreen.GetType().Name + (w.Pop != null ? "+menu" : ""));
        if (k % 5 == 0) lay();
        seen++;
        if (rnd.Next(300) == 0) w.PadMode = !w.PadMode;
        string e = errors();
        if (e != "") { Ok("press " + k + " " + a + " on " + w.TopScreen.GetType().Name + ": " + e, false); return; }
      }
      if (!Settings.Bool("youtube")) Settings.Set("youtube", true);
      if (!Settings.Bool("touch")) Settings.Set("touch", true);
    }
    // Pages that random presses do not reach: the first start, a picture on the whole screen, a piece of news
    Settings.Set("demo", true);
    Pump();
    var few = new Func<Screen>[] {
      () => new Wizard(w, 0), () => new Viewer(w, new List<string> { In("none.png"), In("none2.png") }, 0),
      () => new Reader(w, new NewsItem {
        Title = "T", Body = string.Join("\n", Enumerable.Repeat("A long line of news.", 90)), Url = "https://a.b"
      }), () => Help.Page(w), () => Check.Page(w), () => new Setup(w, 0, 0, "e")
    };
    var rare = few.Concat(Enumerable.Range(0, Setup.Pages.Length).Select(n => (Func<Screen>)(() => new Setup(w, n, 0)))).ToList();
    foreach (var make in rare) for (int k = 0; k < 120; k++) {
      if (k % 12 == 0) { Settings.Set("firstRun", false); Pump(); w.ClosePop(); w.GoTab("home"); w.Push(make()); lay(); }
      kinds.Add(w.TopScreen.GetType().Name);
      w.Do(acts[rnd.Next(acts.Length)]);
      if (k % 4 == 0) lay();
    }
    Settings.Set("firstRun", false);
    Pump();
    Ok("the rare pages were open", new[] { "Wizard", "Viewer", "Reader", "Setup" }.All(kinds.Contains));
    Ok("pages visited: " + string.Join(", ", kinds.OrderBy(x => x)), kinds.Count >= 9);
    Ok("no errors", errors() == "");
    Damaged(w, lay, errors, rnd, presses > 3000 ? 90 : 9);
    Console.WriteLine("      " + seen + " presses, pages: " + string.Join(", ", kinds.OrderBy(x => x)));
  }
  // Files that were edited by hand or damaged: random values of a wrong kind in random places. The launcher opens anyway
  static readonly object[] Odd = {
    null, true, false, -1, 0, 7, 1e30, "", "x", "…", "<b>", "C:\\", "..\\..", "2026-13-45", new string('w', 5000), new object[0],
    new object[] { 1, null, "a", new object[0] }, new Dictionary<string, object>(), new Dictionary<string, object> { { "", null }, { "Id", 5 } }
  };
  static object Harm(object o, Random rnd, int one) {
    if (rnd.Next(one) == 0) return Odd[rnd.Next(Odd.Length)];
    var d = o as Dictionary<string, object>;
    if (d != null) return d.ToDictionary(x => x.Key, x => Harm(x.Value, rnd, one));
    var l = o as System.Collections.IEnumerable;
    return l == null || o is string ? o : l.Cast<object>().Select(x => Harm(x, rnd, one)).ToArray();
  }
  static void Damaged(Win w, Action lay, Func<string> errors, Random rnd, int rounds) {
    Settings.Set("demo", false);
    var g = Library.AddFile(Exe(@"Damaged\one.exe"), false);
    Library.Tag(g, "tag", true);
    Wishes.Add(new Wish { Id = "10", Name = "Wish" });
    Played.Add(g.Id, DateTime.Now.AddHours(-1), DateTime.Now);
    Settings.Set("emus", new object[] { new Dictionary<string, object> { { "exe", g.Exe }, { "folder", box }, { "args", "%1" } } });
    Settings.Set("padMaps", new Dictionary<string, object> { { "20bc6050", new Dictionary<string, object> { { "South", 3 } } } });
    foreach (var x in Settings.Defaults) if (Settings.Get(x.Key) == x.Value) Settings.Quiet(x.Key, x.Value);
    Settings.Set("folders", new[] { In("Damaged folder") });
    Exe(@"Damaged folder\Two\two.exe");
    Library.Scan();
    var files = new[] { "settings.json", "library.json", "wishes.json", "played.json", @"cache\games.json" };
    var good = files.ToDictionary(f => f, f => J.Load(Paths.In(f)));
    Ok("all files are there", good.Values.All(x => x != null));
    for (int k = 0; k < rounds; k++) {
      int one = new[] { 3, 8, 20 }[k % 3];
      foreach (var x in good) { File.Delete(Paths.In(x.Key + ".bak")); File.WriteAllText(Paths.In(x.Key), J.Text(Harm(x.Value, rnd, one))); }
      string at = "";
      try {
        at = "settings"; Settings.Load();
        Settings.Quiet("demo", false);
        at = "library"; Library.Load();
        at = "time"; Played.Forget(); Played.Last(7, DateTime.Now);
        at = "language"; L.Use(Settings.Str("language"));
        at = "scan"; if (k % 5 == 0) Library.Scan();
        at = "window"; w.Rebuild(); lay();
        foreach (string page in new[] { "home", "games", "apps" }) { at = page; w.GoTab(page); lay(); w.Do(Act.Right); w.Do(Act.Menu); lay(); w.ClosePop(); }
        for (int n = 0; n < Setup.Pages.Length; n++) { at = "settings " + Setup.Pages[n]; w.Push(new Setup(w, n, 0)); lay(); }
        at = "wishes"; w.Push(Wishes.Page(w)); lay();
        at = "played"; w.Push(Played.Page(w)); lay();
        foreach (var x in Library.All.Take(3)) { at = "game " + x.Id; w.OpenGame(x); lay(); }
        at = "controller"; Pads.MapOf("20bc6050");
      } catch (Exception e) {
        Ok("damaged " + k + " at " + at + ": " + e, false);
        foreach (var x in good.Keys) File.Copy(Paths.In(x), In("bad-" + k + "-" + Path.GetFileName(x)), true);
        break;
      }
      string bad_ = errors();
      if (bad_ != "") { Ok("damaged " + k + ": " + bad_, false); break; }
    }
    Ok("damaged files: " + rounds, true);
  }
  // One file or one value in the registry is damaged: other games stay, nothing hangs, no store fails as a whole
  static void BadStores(int rounds, int seed) {
    var rnd = new Random(seed);
    Settings.Set("heroic", true);
    Settings.Set("demo", false);
    Func<IStore, int> count = s => { SteamStore.Forget(); return s.Scan().Count(); };
    var usual = Stores.All.ToDictionary(s => s.Id, count);
    Console.WriteLine("      " + string.Join(", ", usual.Select(x => x.Key + " " + x.Value)));
    var files = Directory.GetFiles(box, "*", SearchOption.AllDirectories)
        .Where(f => !f.StartsWith(Paths.Data) && !f.EndsWith(".exe") && new FileInfo(f).Length < 1 << 20).ToList();
    var clock = new System.Diagnostics.Stopwatch(); string slow = "";
    long worst = 0;
    var reg = Reg.Fake;
    for (int k = 0; k < rounds; k++) {
      string file = files[rnd.Next(files.Count)], what = "";
      byte[] good = File.ReadAllBytes(file), b = (byte[])good.Clone();
      if (rnd.Next(4) > 0 || reg.Count == 0) {
        int how = rnd.Next(6);
        if (how == 0) b = b.Take(rnd.Next(b.Length + 1)).ToArray();
        else if (how == 1) for (int j = 0; j < 1 + b.Length / 50; j++) { if (b.Length > 0) b[rnd.Next(b.Length)] = (byte)rnd.Next(256); }
        else if (how == 2) b = new byte[b.Length];
        else if (how == 3) for (int j = 0; j < 3; j++) { if (b.Length > 0) b[rnd.Next(b.Length)] = 255; }
        else if (how == 4) { int at = rnd.Next(b.Length + 1), cut = rnd.Next(b.Length - at + 1); b = b.Take(at).Concat(b.Skip(at + cut)).ToArray(); }
        else { int at = rnd.Next(b.Length + 1); b = b.Take(at).Concat(b.Skip(at / 2)).ToArray(); }
        what = "damage " + how + " of " + file.Substring(box.Length);
        File.WriteAllBytes(file, b);
      } else {
        string one = reg.Keys.ElementAt(rnd.Next(reg.Count));
        var bad_ = new[] { "", "?", "<>|", "C:", "..", "\0", new string('x', 400), "\\\\", "Q:\\none\\at all" };
        Reg.Fake = reg.ToDictionary(x => x.Key, x => x.Key != one ? x.Value : x.Value.ToDictionary(v => v.Key, v => bad_[rnd.Next(bad_.Length)],
            StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        what = "registry " + one;
      }
      foreach (var s in Stores.All) {
        clock.Restart();
        try { count(s); } catch (Exception e) { Ok("round " + k + ", " + s.Id + " fails after " + what + ": " + e, false); }
        if (clock.ElapsedMilliseconds > worst) { worst = clock.ElapsedMilliseconds; slow = s.Id + " after " + what; }
      }
      try {
        Loads.Now(); Loads.Busy(); Wishes.Account(SteamStore.Root);
        foreach (string id in new[] { "10", "20", "22" }) Feats.Of(new Game { Store = "steam", SteamId = id });
      } catch (Exception e) { Ok("round " + k + ", steam extras fail after " + what + ": " + e, false); }
      File.WriteAllBytes(file, good);
      Reg.Fake = reg;
      if (bad > 5) break;
    }
    Same("a disk", Known.Full("C:"), "C:\\"); Same("a disk with a slash", Known.Full("c:/"), "c:\\"); Same("a folder", Known.Full(" \"D:/Games/One/\" "), "D:\\Games\\One");
    Same("a network folder", Known.Full("\\\\nas\\games\\"), "\\\\nas\\games");
    foreach (string x in new[] { "..", "Games", "C:Games", "\\Games", ".", "" }) Same("not a whole path: " + x, Known.Full(x), "");
    Ok("a whole disk is not a game", Folders.GuessExe("C:\\") == null);
    Ok("a scan never takes long: " + worst + " ms, " + slow, worst < 3000);
    foreach (var s in Stores.All) Same("everything is back: " + s.Id, count(s), usual[s.Id]);
  }
  static void Pump() {
    System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke((Action)(() => { }),
        System.Windows.Threading.DispatcherPriority.Background);
  }
}
}
