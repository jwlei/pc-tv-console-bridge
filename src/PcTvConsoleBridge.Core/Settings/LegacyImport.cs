using System.Globalization;
using PcTvConsoleBridge.Core.Placement;

namespace PcTvConsoleBridge.Core.Settings;

/// <summary>
/// Reads the state file of the old AutoHotkey script (tv-mode.ini): [Placement] "exe|side=id,dx,dy,w,h,max" and
/// [Routed] "exe=1", so remembered window spots and sound routes carry over.
/// </summary>
public static class LegacyImport
{
    public static AppState Merge(AppState state, string iniText)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(iniText);
        var placements = new Dictionary<string, SavedPlacement>(state.Placements, StringComparer.Ordinal);
        var routed = new HashSet<string>(state.SoundOnTv, StringComparer.OrdinalIgnoreCase);
        string section = "";
        foreach (string raw in iniText.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == ';')
            {
                continue;
            }
            if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim();
                continue;
            }
            int eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                continue;
            }
            string key = line[..eq].Trim().ToLowerInvariant(), value = line[(eq + 1)..].Trim();
            if (section.Equals("Routed", StringComparison.OrdinalIgnoreCase) && key.EndsWith(".exe", StringComparison.Ordinal))
            {
                routed.Add(key);
            }
            else if (section.Equals("Placement", StringComparison.OrdinalIgnoreCase) && Parse(value) is SavedPlacement p
                     && (key.EndsWith("|tv", StringComparison.Ordinal) || key.EndsWith("|desk", StringComparison.Ordinal)))
            {
                placements.TryAdd(key, p);   // existing (newer) spots win
            }
        }
        return state with { Placements = placements, SoundOnTv = [.. routed.Order(StringComparer.Ordinal)] };
    }

    private static SavedPlacement? Parse(string value)
    {
        string[] v = value.Split(',');
        if (v.Length != 6 || v[0].Length == 0)
        {
            return null;
        }
        int[] n = new int[5];
        for (int i = 0; i < 5; i++)
        {
            if (!int.TryParse(v[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i]))
            {
                return null;
            }
        }
        return n[2] > 0 && n[3] > 0 ? new SavedPlacement(v[0], n[0], n[1], n[2], n[3], n[4] != 0) : null;
    }
}
