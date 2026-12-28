// Music on the page of a game: the player's own files, then the music that lies in the folder of the game,
// then official 30-second samples of its soundtrack from the open catalogue of Apple. No covers and no strange songs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Threading;

namespace YakL {

class Track { public string Id = "", Name = "", By = "", Url = ""; }

static class Tunes {
  const long Limit = 100L << 20;
  static string Dir { get { return Path.Combine(Paths.Cache, "tunes"); } }

  // ---------- the right album ----------
  static string Bare(string s) {
    var b = new StringBuilder();
    foreach (char c in (s ?? "").Normalize(NormalizationForm.FormD))
      if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
    return b.ToString().ToLowerInvariant();
  }
  // The name of the game without "original soundtrack", "deluxe edition" and so on
  public static string Core(string s) {
    s = Regex.Replace(Bare(s), @"\s-\s(single|ep)\s*$", " ");
    s = Regex.Replace(s, @"\b(the music of|music from|music of|director'?s cut|definitive edition|enhanced edition|game of the year|original|official|video|games?|soundtracks?|score|ost|deluxe|ultimate|premium|extended|complete|edition|remastered|and|vol(ume)?\.?\s*(\d+|[ivx]+))\b", " ");
    return Text.Norm(s);
  }
  static readonly Regex Alien = new Regex(@"cover|tribute|lullab|piano|karaoke|8.?bit|lo-?fi|remix|violin|guitar|motion picture|\bfilm\b|\bmovie\b|television|\btv\b|netflix|broadway|theme guys|meditat|relax|inspired by|rendition|sleep|metal version", Rx.Any),
      AlienSong = new Regex(@"cover|remix|karaoke|rendition|tribute", Rx.Any),
      Sound = new Regex(@"soundtrack|\bscore\b|\bost\b|music (of|from)", Rx.Any);
  static List<object> Rows(string json) { return J.List(J.Parse(json), "results"); }
  // When it is not sure: silence is better than somebody else's song
  public static string Album(string json, string name) {
    string want = Core(name), raw = Bare(name).Trim(), best = "";
    if (want.Length < 3) return "";
    long top = 0;
    foreach (object x in Rows(json)) {
      string al = J.Str(x, "collectionName"), id = J.Str(x, "collectionId"), kind = J.Str(x, "primaryGenreName");
      long n = J.Num(x, "trackCount");
      if (n <= 0 || !Regex.IsMatch(id, @"^\d+$") || Alien.IsMatch(al) || Alien.IsMatch(J.Str(x, "artistName"))) continue;
      bool sound = Sound.IsMatch(al), genre = kind == "Soundtrack" || kind == "Video Game";
      int fit = 0;
      if (Core(al) == want && (n >= 3 && (sound || genre) || sound && Regex.IsMatch(al, "original|official", Rx.Any))) fit = 2;
      else if (raw.Length >= 8 && n >= 3 && sound && Regex.IsMatch(Bare(al), "^" + Regex.Escape(raw) + @"\s*(:|-|–)")) fit = 1;
      if (fit == 0) continue;
      long mark = fit * 10000 + (Regex.IsMatch(al, @"\bvol", Rx.Any) ? 0 : 2000) + (Regex.IsMatch(al, "soundtrack", Rx.Any) ? 1000 : 0)
          + Math.Min(n, 999);
      if (mark > top) { top = mark; best = id; }
    }
    return best;
  }
  static bool Good(string url) { return Regex.IsMatch(url, @"^https://[\w.-]+\.(apple|mzstatic)\.com/[\w./%-]+$") && !url.Contains(".."); }
  // The main theme first, then as in the album
  public static List<Track> Songs(string json, string name) {
    string want = Core(name);
    Func<object, string, long> num = (x, k) => { long n = J.Num(x, k); return n > 0 ? n : 999; };
    return Rows(json).Where(x => Good(J.Str(x, "previewUrl")) && Regex.IsMatch(J.Str(x, "trackId"), @"^\d+$")
            && !AlienSong.IsMatch(J.Str(x, "trackName")))
        .OrderByDescending(x => Regex.IsMatch(J.Str(x, "trackName"), @"\b(main )?theme\b", Rx.Any) || Core(J.Str(x, "trackName")) == want)
        .ThenBy(x => num(x, "discNumber")).ThenBy(x => num(x, "trackNumber")).Take(10).Select(x => new Track {
          Id = J.Str(x, "trackId"), Name = J.Str(x, "trackName"), By = J.Str(x, "artistName"), Url = J.Str(x, "previewUrl")
        }).ToList();
  }

  // ---------- where the music comes from ----------
  static readonly Regex Files = new Regex(@"\.(mp3|m4a|wma|wav|flac)$", Rx.Any),
      Place = new Regex(@"^(music|soundtracks?|ost|bgm)$", Rx.Any);
  static List<Track> In(string dir, long least) {
    try {
      return !Directory.Exists(dir) ? new List<Track>() : new DirectoryInfo(dir).GetFiles().Where(f => Files.IsMatch(f.Name)
          && f.Length >= least).Select(f => new Track { Url = f.FullName }).ToList();
    } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return new List<Track>(); }
  }
  static List<string> Dirs(string dir) {
    try { return Directory.GetDirectories(dir).Take(60).ToList(); }
    catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return new List<string>(); }
  }
  public static List<Track> Mine(Game g) { return Mix(In(Music.DirOf(g), 0)); }
  // Whole songs only: small files are the sounds of buttons
  public static List<Track> OfGame(Game g) {
    if (g.Dir == "" || !Directory.Exists(g.Dir)) return new List<Track>();
    var a = Dirs(g.Dir);
    return Mix(a.Concat(a.SelectMany(Dirs)).Where(d => Place.IsMatch(Path.GetFileName(d))).Take(5).SelectMany(d => In(d, 900 << 10)).ToList());
  }
  static List<Track> Mix(List<Track> l) { var r = new Random(); return l.OrderBy(x => r.Next()).Take(40).ToList(); }
  static string FileOf(Game g) { return "tunes_" + Paths.Safe(g.AppId != "" ? g.AppId : g.Id) + ".json"; }
  static List<Track> Kept(Game g) {
    string f = Path.Combine(Paths.Cache, "web", Paths.Safe(FileOf(g))), s = Net.Had(FileOf(g));
    if (s == null) return null;
    try {
      var l = J.List(J.Parse(s)).Select(x => new Track { Id = J.Str(x, "id"), Name = J.Str(x, "name"), By = J.Str(x, "by"), Url = J.Str(x, "url") })
          .Where(x => Good(x.Url) && Regex.IsMatch(x.Id, @"^\d+$")).ToList();
      return (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays < (l.Count > 0 ? 45 : 10) || !Net.Allowed ? l : null;
    } catch (ArgumentException) { return null; }
  }
  // Only the name of the game goes out. Slow: call from a background thread
  public static List<Track> Find(Game g) {
    var l = Kept(g);
    if (l != null) return l;
    l = new List<Track>();
    if (!Net.Allowed) return l;
    try {
      string full = Online.FullName(g);
      foreach (string n in new[] { full, g.Title }.Where(x => !string.IsNullOrEmpty(x)).Distinct()) {
        string q = Regex.Replace(n, @"[™®©:,]", " ") + " original soundtrack";
        string al = Album(Net.Get("https://itunes.apple.com/search?media=music&entity=album&limit=100&country=US&term="
            + Uri.EscapeDataString(q)), n);
        if (al != "") l = Songs(Net.Get("https://itunes.apple.com/lookup?entity=song&limit=200&country=US&id=" + al), n);
        if (l.Count > 0) break;
      }
      Net.Keep(Path.Combine(Paths.Cache, "web", Paths.Safe(FileOf(g))), new UTF8Encoding(false).GetBytes(J.Text(l.Select(x =>
          (object)new Dictionary<string, object> { { "id", x.Id }, { "name", x.Name }, { "by", x.By }, { "url", x.Url } }).ToArray())));
      Log.Write("music of " + g.Title + ": " + l.Count);
    } catch (Exception e) { Log.Error("music of " + g.Title, e); }
    return l;
  }
  // The player of Windows does not take music from the internet: the sample lies on the disk first
  static readonly object loading = new object();
  public static string Ready(Track t) {
    if (t.Id == "") return File.Exists(t.Url) ? t.Url : null;
    string f = Path.Combine(Dir, t.Id + ".m4a");
    lock (loading)
      try {
        if (File.Exists(f)) { File.SetLastWriteTimeUtc(f, DateTime.UtcNow); return f; }
        if (!Net.Allowed || !Net.Keep(f, Net.Bytes(t.Url))) return null;
        long sum = 0;
        foreach (var x in new DirectoryInfo(Dir).GetFiles("*.m4a").OrderByDescending(x => x.LastWriteTimeUtc)) {
          sum += x.Length;
          if (sum > Limit) try { x.Delete(); } catch (IOException) { }
        }
        return f;
      } catch (Exception e) { Log.Error("music file", e); return null; }
  }
}

// Plays while the page of a game is open: comes softly and goes softly
static class Music {
  public static string DirOf(Game g) { return Paths.In("music", Paths.Safe(g.Title)); }
  // The player's own music is more important than the sound of a trailer. The found one gives way to it
  public static bool Own { get { return id != "" && own && player != null; } }
  static bool hold;
  public static bool Hold { get { return hold; } set { hold = value; } }      // the trailer is speaking
  public static bool Front = true;      // the launcher is the window in front
  public static Action<string> Says;      // what is playing, for the page
  static string id = "";
  static bool own;
  static int ask, at, bad;
  static List<Track> list = new List<Track>();
  static MediaPlayer player;
  static readonly List<MediaPlayer> leaving = new List<MediaPlayer>();
  static DispatcherTimer timer;
  static double gain;
  static bool waits;
  static double Loud { get { return Math.Max(0, Math.Min(100, Settings.Int("musicVolume"))) / 100.0; } }

  public static void Play(Game g) {
    if (id == g.Id) return;
    Stop();
    if (Ui.Still || Runner.Now != null || g.Quiet || g.Store == "demo") return;
    bool mine = Settings.Bool("music"), find = Settings.Bool("musicFind");
    if (!mine && !find) return;
    id = g.Id;
    int me = ask;
    var ui = Dispatcher.CurrentDispatcher;
    Work.Run("music", () => {
      System.Threading.Thread.Sleep(700);      // the player may only be passing by
      if (me != ask) return;
      var l = mine ? Tunes.Mine(g) : new List<Track>();
      bool o = l.Count > 0;
      if (l.Count == 0 && find) l = Tunes.OfGame(g);
      if (l.Count == 0 && find && me == ask) l = Tunes.Find(g);
      if (l.Count > 0) ui.BeginInvoke((Action)(() => { if (me != ask) return; list = l; own = o; at = bad = 0; Next(me); }));
    });
  }
  static void Next(int me) {
    var t = list[at % list.Count];
    var ui = Dispatcher.CurrentDispatcher;
    Work.Run("music", () => {
      string f = Tunes.Ready(t);
      ui.BeginInvoke((Action)(() => {
        if (me != ask) return;
        if (f == null) { Skip(me); return; }
        var p = new MediaPlayer { Volume = 0 };
        p.MediaEnded += (s, e) => { if (player == p) { bad = 0; Skip(me); } };
        p.MediaFailed += (s, e) => { Log.Error("music " + Path.GetFileName(f), e.ErrorException); if (player == p) Skip(me); };
        gain = 0;
        waits = false;
        player = p;
        p.Open(new Uri(f));
        p.Play();
        if (Says != null) Says(t.Id == "" ? "" : t.By + "   ·   " + t.Name);
        if (timer == null) {
          timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
          timer.Tick += (s, e) => Step(.05);
        }
        timer.Start();
      }));
    });
  }
  static void Skip(int me) {
    if (player != null) { player.Close(); player = null; }
    at++;
    if (++bad > Math.Min(4, list.Count)) { if (Says != null) Says(""); return; }      // nothing of it plays
    Next(me);
  }
  static void Step(double dt) {
    foreach (var p in leaving.ToList()) {
      p.Volume = Math.Max(0, p.Volume - dt * .8);
      if (p.Volume <= .001) { p.Close(); leaving.Remove(p); }
    }
    if (player != null) {
      bool quiet = hold && !own || !Front;
      if (waits && !quiet) { waits = false; player.Play(); }
      gain = Math.Max(0, Math.Min(1, gain + (quiet ? -dt / .7 : dt / 2)));
      if (quiet && gain <= 0 && !waits) { waits = true; player.Pause(); }
      double left = player.NaturalDuration.HasTimeSpan ? (player.NaturalDuration.TimeSpan - player.Position).TotalSeconds : 9;
      player.Volume = Loud * gain * Math.Max(0, Math.Min(1, left / 2));
      if (player.Position.TotalSeconds > 1) bad = 0;
    } else if (leaving.Count == 0) timer.Stop();
  }
  public static void Stop() {
    ask++;
    id = "";
    own = false;
    list = new List<Track>();
    if (Says != null) Says("");
    if (player == null) return;
    leaving.Add(player);
    player = null;
  }
  // The folder is made when it is needed
  public static void Folder(Game g) {
    if (Test.NoDialogs) return;
    Directory.CreateDirectory(DirOf(g));
    Runner.Explore(DirOf(g));
  }
  public static void Menu(Win w, Game g) {
    w.Show(Popup.Menu(L.T("game.music"), new[] {
      new Entry { Text = L.T("tune.here"), Check = () => !g.Quiet, Stay = true, Do = () => {
        g.Quiet = !g.Quiet;
        Library.Keep(g, false);
        if (g.Quiet) Stop(); else if (w.TopScreen is GamePage) Play(g);
      } },
      new Entry { Icon = "\uE8B7", Text = L.T("tune.folder"), Do = () => Folder(g) }
    }));
  }
}
}
