// BETA. The video that was not watched to the end. Only the last one is remembered, on this PC.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace YakL {

class Clip {
  public string Id = "", Title = "", By = "";
  public int At, Len;
  public long When;
  public bool Ad, Small;
  public int Left { get { return Math.Max(1, (Len - At + 30) / 60); } }
}

static class Clips {
  static string FilePath { get { return Paths.In("youtube.json"); } }
  // Asked in the page: which video, where it stands
  public const string Script = "(()=>{const v=document.querySelector('video.html5-main-video')||document.querySelector('video');"
      + "const p=document.querySelector('.html5-video-player');const t=document.querySelector('h1.ytd-watch-metadata');"
      + "const b=document.querySelector('ytd-watch-metadata #channel-name a');"
      + "return JSON.stringify({id:location.pathname=='/watch'?new URLSearchParams(location.search).get('v')||'':'',"
      + "at:v?Math.floor(v.currentTime):0,len:v&&isFinite(v.duration)?Math.floor(v.duration):0,"
      + "title:t?t.innerText:document.title.replace(/ - YouTube$/,''),by:b?b.innerText:'',"
      + "ad:!!(p&&p.classList.contains('ad-showing')),small:!!document.pictureInPictureElement})})()";
  public const string ToCorner = "(async()=>{const v=document.querySelector('video.html5-main-video')||document.querySelector('video');"
      + "if(!v||v.readyState<1)return 'none';try{if(document.fullscreenElement)await document.exitFullscreen();"
      + "await v.requestPictureInPicture();return 'ok'}catch(e){return ''+e}})()";
  public const string FromCorner = "(async()=>{try{if(document.pictureInPictureElement)await document.exitPictureInPicture()}catch(e){}return 'ok'})()";
  public static Clip Read(string json) {
    object o;
    try { o = J.Parse(json ?? ""); } catch (ArgumentException) { return null; }
    if (o == null) return null;
    string id = J.Str(o, "id");
    return new Clip {
      Id = Regex.IsMatch(id, @"^[\w-]{11}$") ? id : "", Title = Regex.Replace(J.Str(o, "title"), @"\s+", " ").Trim(),
      By = J.Str(o, "by").Trim(), At = (int)Math.Min(1 << 30, J.Num(o, "at")), Len = (int)Math.Min(1 << 30, J.Num(o, "len")),
      Ad = J.Bool(o, "ad"), Small = J.Bool(o, "small"), When = J.Num(o, "when")
    };
  }
  // Short ones, the very beginning and the titles at the end do not count
  public static bool Worth(Clip c) {
    return c != null && c.Id != "" && c.Title != "" && c.Len >= 180 && c.At >= 30 && c.Len - c.At > Math.Max(20, c.Len / 20);
  }
  public static void Take(Clip c) {
    if (c == null || c.Ad || c.Id == "" || !Settings.Bool("tubeResume")) return;
    if (Worth(c)) {
      J.Save(FilePath, new Dictionary<string, object> {
        { "id", c.Id }, { "title", c.Title }, { "by", c.By }, { "at", c.At }, { "len", c.Len }, { "when", Library.Unix(DateTime.UtcNow) }
      });
      return;
    }
    // Watched to the end
    var had = Last();
    if (had != null && had.Id == c.Id && c.At >= 30) Drop();
  }
  public static Clip Last() {
    if (!Settings.Bool("tubeResume") || !File.Exists(FilePath)) return null;
    var c = Read(J.Text(J.Load(FilePath)));
    return Worth(c) && Library.Unix(DateTime.UtcNow) - c.When < 14 * 86400 ? c : null;
  }
  public static void Drop() {
    try { File.Delete(FilePath); File.Delete(FilePath + ".bak"); } catch (Exception e) { Log.Error("youtube", e); }
  }
  // Three seconds back: easier to remember what it was about
  public static string Url(Clip c) { return "https://www.youtube.com/watch?v=" + c.Id + "&t=" + Math.Max(0, c.At - 3) + "s"; }
}
}
