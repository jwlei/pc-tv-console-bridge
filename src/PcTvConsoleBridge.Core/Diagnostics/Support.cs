using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PcTvConsoleBridge.Core.Diagnostics;

/// <summary>
/// Removes personal details from text that may be shared in a public bug report: IP and network (MAC) addresses, the
/// TV's name, screen hardware IDs, the Windows user name in paths, and keys. Each different value gets its own
/// placeholder (screen-1, screen-2…), so the report still makes sense.
/// </summary>
public sealed partial class Redactor
{
    private readonly List<(string Value, string Placeholder)> _known = [];
    private readonly string? _userName;

    /// <param name="hostNames">The TV's name and similar values to hide.</param>
    /// <param name="screenIds">Screen hardware IDs to hide.</param>
    /// <param name="secrets">Keys to hide entirely.</param>
    public Redactor(IEnumerable<string> hostNames, IEnumerable<string> screenIds, IEnumerable<string> secrets, string? userName)
    {
        ArgumentNullException.ThrowIfNull(hostNames);
        ArgumentNullException.ThrowIfNull(screenIds);
        ArgumentNullException.ThrowIfNull(secrets);
        foreach (string s in secrets.Where(s => s.Length >= 4))
        {
            _known.Add((s, "<key>"));
        }
        foreach (string h in hostNames.Where(h => h.Length >= 2).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            _known.Add((h, "<tv-name>"));
        }
        int n = 0;
        foreach (string id in screenIds.Where(i => i.Length >= 3).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            _known.Add((id, $"screen-{++n}"));
        }
        _known.Sort((a, b) => b.Value.Length.CompareTo(a.Value.Length));   // longest first
        _userName = string.IsNullOrWhiteSpace(userName) ? null : userName;
    }

    public string Clean(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach ((string value, string placeholder) in _known)
        {
            text = text.Replace(value, placeholder, StringComparison.OrdinalIgnoreCase);
        }
        if (_userName is not null)
        {
            text = Regex.Replace(text, @"(?<=\\Users\\{1,2})" + Regex.Escape(_userName) + @"(?=\\|\b)", "<user>",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }
        text = WindowTitle().Replace(text, "window '<title>'");   // logs from older versions had window titles
        text = Mac().Replace(text, "<mac>");
        string source = text;
        text = Ipv4().Replace(text, m => IsVersion(source, m.Index) ? m.Value : "<ip>");
        return text;
    }

    /// <summary>Settings for sharing: personal fields emptied (not just hidden), then the rest cleaned.</summary>
    public string CleanSettings(string settingsJson)
    {
        ArgumentNullException.ThrowIfNull(settingsJson);
        try
        {
            if (JsonNode.Parse(settingsJson) is JsonObject root && root["tv"] is JsonObject tv)
            {
                foreach (string field in new[] { "host", "fallbackIp", "macAddress", "lgClientKey", "lgCertificate" })
                {
                    if (tv[field] is JsonValue v && v.TryGetValue(out string? s) && s.Length > 0)
                    {
                        tv[field] = "<removed>";
                    }
                }
                settingsJson = root.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // a local text file
                });
            }
        }
        catch (JsonException)
        {
            // Not JSON: cleaned as text below.
        }
        return Clean(settingsJson);
    }

    /// <summary>A four-part number right after "version " or "Bridge " is the app's version, not an address.</summary>
    private static bool IsVersion(string text, int index)
    {
        string before = text[Math.Max(0, index - 8)..index];
        return before.EndsWith("version ", StringComparison.OrdinalIgnoreCase) || before.EndsWith("Bridge ", StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Ipv4();

    [GeneratedRegex(@"window '[^'\r\n]*'", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex WindowTitle();

    [GeneratedRegex(@"\b[0-9A-Fa-f]{2}(?:[:-][0-9A-Fa-f]{2}){5}\b", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Mac();
}

/// <summary>Reads GitHub's "latest release" answer and compares versions (the update check is opt-in).</summary>
public static class UpdateCheck
{
    public const string ReleasesApi = "https://api.github.com/repos/jwlei/pc-tv-console-bridge/releases/latest";
    public const string ReleasesPage = "https://github.com/jwlei/pc-tv-console-bridge/releases/";

    /// <summary>(version, page) of the latest release; null when unreadable or the page isn't this project's.</summary>
    public static (Version Version, string Url)? Parse(string? json)
    {
        try
        {
            if (JsonNode.Parse(json ?? "") is not JsonObject o || (string?)o["tag_name"] is not string tag ||
                (string?)o["html_url"] is not string url || !url.StartsWith(ReleasesPage, StringComparison.Ordinal) ||
                o["draft"]?.GetValue<bool>() == true || o["prerelease"]?.GetValue<bool>() == true)
            {
                return null;
            }
            return Version.TryParse(tag.TrimStart('v', 'V'), out Version? v) ? (v, url) : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    public static bool IsNewer(Version latest, Version current)
    {
        ArgumentNullException.ThrowIfNull(latest);
        ArgumentNullException.ThrowIfNull(current);
        static Version Norm(Version v) => new(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0));
        return Norm(latest) > Norm(current);
    }
}
