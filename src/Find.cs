// Search in the list of games: forgives short names (rdr2), a forgotten keyboard layout and one wrong letter.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace YakL {

static class Find {
  // Small letters without accents and strokes: "Pokémon" is found by "pokemon"
  public static string Fold(string s) {
    var b = new StringBuilder();
    foreach (char c in (s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD)) {
      if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
      int k = "łøđıæœ".IndexOf(c);
      if (c == 'ß') b.Append("ss"); else b.Append(k >= 0 ? "lodiao"[k] : c);
    }
    return b.ToString();
  }
  static readonly string[] Roman = { "", "", "ii", "iii", "iv", "v", "vi", "vii", "viii", "ix", "x", "xi", "xii", "xiii", "xiv", "xv", "xvi" };
  // Words and numbers. Roman numbers become usual ones, so "gta 5" finds "Grand Theft Auto V"
  static List<string> Words(string s) {
    return Regex.Matches(Regex.Replace(Fold(s), "['’`]", ""), @"\p{L}+|\p{N}+").Cast<Match>().Select(m => {
      int n = m.Value == "" ? -1 : Array.IndexOf(Roman, m.Value);
      return n > 1 ? n.ToString(CultureInfo.InvariantCulture) : m.Value;
    }).ToList();
  }
  static string Initials(IEnumerable<string> words) { return string.Concat(words.Select(w => char.IsDigit(w[0]) ? w : w.Substring(0, 1))); }

  // The smaller, the better. -1: does not fit
  public static int Rank(string title, string ask) {
    var t = Words(title);
    var q = Words(ask);
    string all = string.Concat(t), one = string.Concat(q);
    if (one == "") return 0;
    if (all.StartsWith(one, StringComparison.Ordinal)) return 0;
    if (t.Any(w => w.StartsWith(one, StringComparison.Ordinal))) return 1;
    if (one.Length > 1 && (Initials(t).StartsWith(one, StringComparison.Ordinal)
        || Initials(t.Where(w => w != "of" && w != "the" && w != "and" && w != "a")).StartsWith(one, StringComparison.Ordinal))) return 2;
    if (all.Contains(one)) return 3;
    return q.Count > 1 && q.All(w => t.Any(x => x.StartsWith(w, StringComparison.Ordinal))) ? 4 : -1;
  }

  const string Latin = "qwertyuiop[]asdfghjkl;'zxcvbnm,.`", Cyrillic = "йцукенгшщзхъфывапролджэячсмитьбюё";
  // What would have been typed with the other layout: "цшесрук" is "witcher"
  public static string Swap(string s) {
    s = (s ?? "").ToLowerInvariant().Replace('і', 'ы').Replace('ї', 'ъ').Replace('є', 'э').Replace('ґ', 'ё');
    bool back = s.Any(c => Cyrillic.IndexOf(c) >= 0);
    string from = back ? Cyrillic : Latin, to = back ? Latin : Cyrillic;
    return string.Concat(s.Select(c => { int k = from.IndexOf(c); return k < 0 ? c : to[k]; }));
  }

  // The fewest wrong letters between the question and any part of the name
  public static int Wrong(string title, string ask) {
    string t = string.Concat(Words(title)), q = string.Concat(Words(ask));
    var row = new int[t.Length + 1];
    for (int i = 1; i <= q.Length; i++) {
      int left = i, corner = row[0];
      row[0] = i;
      for (int j = 1; j <= t.Length; j++) {
        int here = Math.Min(Math.Min(row[j], left) + 1, corner + (q[i - 1] == t[j - 1] ? 0 : 1));
        corner = row[j];
        row[j] = left = here;
      }
    }
    return row.Min();
  }

  // Exact answers first. The other layout and wrong letters only when there are none
  public static List<Game> In(List<Game> l, string ask) {
    if (string.Concat(Words(ask)) == "" && string.Concat(Words(Swap(ask))) == "") return l;
    foreach (string q in new[] { ask, Swap(ask) }) {
      if (Words(q).Count == 0) continue;
      var r = l.Select(g => new { G = g, N = Rank(g.Title, q) }).Where(x => x.N >= 0).OrderBy(x => x.N).Select(x => x.G).ToList();
      if (r.Count > 0) return r;
    }
    int size = string.Concat(Words(ask)).Length, may = size < 4 ? 0 : size < 8 ? 1 : 2;
    return may == 0 ? new List<Game>() : l.Select(g => new { G = g, N = Wrong(g.Title, ask) }).Where(x => x.N <= may).OrderBy(x => x.N)
        .Select(x => x.G).ToList();
  }
}
}
