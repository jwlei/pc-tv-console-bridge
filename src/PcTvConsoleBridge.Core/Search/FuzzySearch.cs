using System.Globalization;

namespace PcTvConsoleBridge.Core.Search;

/// <summary>
/// Forgiving matching for the settings search: whole phrase, word starts, small typos ("hdmi" ~ "hmdi", "notifcation")
/// and letters in order ("tvmd" → "TV mode"). Higher scores are better matches; null = no match.
/// </summary>
public static class FuzzySearch
{
    public static int? Score(string query, string text)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(text);
        string q = Normalize(query), t = Normalize(text);
        if (q.Length == 0 || t.Length == 0)
        {
            return null;
        }

        int at = t.IndexOf(q, StringComparison.Ordinal);
        if (at >= 0)
        {
            // The whole phrase: best at the start of the text, then at a word start.
            return 1000 - Math.Min(at, 100) + (at == 0 ? 200 : t[at - 1] == ' ' ? 100 : 0) - Math.Min(t.Length / 10, 50);
        }

        string[] words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string[] parts = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int total = 0;
        bool all = true;
        foreach (string part in parts)
        {
            int best = 0;
            foreach (string w in words)
            {
                best = Math.Max(best, WordScore(part, w));
            }
            if (best == 0)
            {
                all = false;
                break;
            }
            total += best;
        }
        if (all)
        {
            return 400 + total / parts.Length - Math.Min(t.Length / 10, 50);
        }

        // Letters in order, close together (abbreviations).
        string compactQ = q.Replace(" ", "", StringComparison.Ordinal);
        return Subsequence(compactQ, t) is int spread && compactQ.Length >= 3 && spread <= compactQ.Length * 3
            ? 200 - spread
            : null;
    }

    /// <summary>How well one typed word matches one word of the text: prefix, inside, or one or two typos.</summary>
    private static int WordScore(string part, string word)
    {
        if (word.StartsWith(part, StringComparison.Ordinal))
        {
            return 300;
        }
        if (part.Length >= 3 && word.Contains(part, StringComparison.Ordinal))
        {
            return 200;
        }
        if (part.Length < 3)
        {
            return 0;
        }
        int allowed = part.Length >= 7 ? 2 : 1;
        // Compare with the word, and with its start as long as the typed part (typing a word halfway, with a typo).
        string head = word.Length > part.Length ? word[..part.Length] : word;
        int distance = Math.Min(Distance(part, word), Distance(part, head));
        return distance <= allowed ? 150 - 40 * distance : 0;
    }

    /// <summary>Edit distance with swapped neighbours counting as one edit.</summary>
    private static int Distance(string a, string b)
    {
        int[,] d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }
        for (int j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }
        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
        }
        return d[a.Length, b.Length];
    }

    /// <summary>The letters of <paramref name="q"/> in order inside <paramref name="t"/>: how many characters they span
    /// beyond their own count (0 = right next to each other), or null.</summary>
    private static int? Subsequence(string q, string t)
    {
        int start = -1, qi = 0;
        for (int i = 0; i < t.Length && qi < q.Length; i++)
        {
            if (t[i] == q[qi])
            {
                if (qi == 0)
                {
                    start = i;
                }
                qi++;
                if (qi == q.Length)
                {
                    return i - start + 1 - q.Length;
                }
            }
        }
        return null;
    }

    /// <summary>Lower case, letters and digits only, single spaces (also joins spaced-out headings "H D R").</summary>
    private static string Normalize(string s)
    {
        var chars = new List<char>(s.Length);
        foreach (char c in s.ToLower(CultureInfo.CurrentCulture))
        {
            if (char.IsLetterOrDigit(c))
            {
                chars.Add(c);
            }
            else if (chars.Count > 0 && chars[^1] != ' ')
            {
                chars.Add(' ');
            }
        }
        string n = new string([.. chars]).Trim();
        // "H D R" (headings spaced letter by letter) → "HDR".
        return n.Length > 2 && n.Split(' ').All(w => w.Length == 1) ? n.Replace(" ", "", StringComparison.Ordinal) : n;
    }
}
