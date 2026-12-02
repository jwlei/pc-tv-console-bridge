using System.Collections.Concurrent;
using System.Text.Json;

namespace PcTvConsoleBridge.Core;

/// <summary>
/// Translations of the app's text. The English text is the key (as in gettext), so the code stays readable and a
/// translation file is a plain JSON object { "English text": "translated text" } in a "lang" folder (next to the
/// program, or in the app's settings folder), e.g. lang\de.json. Missing entries stay English. Every text asked for
/// is remembered, so "--export-strings" can write a file to translate.
/// </summary>
public static class Localization
{
    private const int MaxFileBytes = 2 * 1024 * 1024;
    private static readonly ConcurrentDictionary<string, byte> Seen = new(StringComparer.Ordinal);
    private static IReadOnlyDictionary<string, string> s_translations = new Dictionary<string, string>();

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 4,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The language in use ("" = English).</summary>
    public static string Language { get; private set; } = "";

    /// <summary>The translation of <paramref name="english"/>, or the English text.</summary>
    public static string Tr(string english)
    {
        if (string.IsNullOrEmpty(english))
        {
            return english;
        }
        Seen.TryAdd(english, 0);
        return s_translations.TryGetValue(english, out string? t) && t.Length > 0 ? t : english;
    }

    /// <summary>A text with values: Tr("Starting {0}", name). The translation keeps the {0} placeholders.</summary>
    public static string Tr(string englishTemplate, params object?[] values)
    {
        string template = Tr(englishTemplate);
        try
        {
            return string.Format(System.Globalization.CultureInfo.CurrentCulture, template, values);
        }
        catch (FormatException)
        {
            return string.Format(System.Globalization.CultureInfo.CurrentCulture, englishTemplate, values);   // broken translation
        }
    }

    /// <summary>Reads a translation file's text. Null when it isn't a JSON object of texts.</summary>
    public static IReadOnlyDictionary<string, string>? Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > MaxFileBytes)
        {
            return null;
        }
        try
        {
            Dictionary<string, string>? map = JsonSerializer.Deserialize<Dictionary<string, string>>(json, ReadOptions);
            return map is null ? null : new Dictionary<string, string>(map.Where(p => p.Value is not null), StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static void Use(string language, IReadOnlyDictionary<string, string> translations)
    {
        ArgumentNullException.ThrowIfNull(translations);
        Language = language;
        s_translations = translations;
    }

    /// <summary>The texts asked for so far, with their current translation ("" when none), for a translation file.</summary>
    public static string Template()
    {
        var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string key in Seen.Keys)
        {
            all[key] = s_translations.TryGetValue(key, out string? t) ? t : "";
        }
        return JsonSerializer.Serialize(all, WriteOptions);
    }
}
