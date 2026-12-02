using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using PcTvConsoleBridge.Core;

namespace PcTvConsoleBridge.App;

/// <summary>Finds and loads translation files: lang\&lt;code&gt;.json next to the program or in the app's settings folder.</summary>
internal static partial class Languages
{
    /// <summary>The language codes there are translation files for (English is always there).</summary>
    public static IReadOnlyList<string> Available(AppPaths paths) =>
        [.. Folders(paths).Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, "*.json")).Select(f => Path.GetFileNameWithoutExtension(f))
            .Concat(Embedded().Select(n => n["lang.".Length..^".json".Length]))
            .Where(c => Code().IsMatch(c)).Distinct(StringComparer.OrdinalIgnoreCase).Order()];

    private static IEnumerable<string> Embedded() =>
        typeof(Languages).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("lang.", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal));

    /// <summary>Uses <paramref name="wanted"/> (empty = Windows' language) when a translation exists, else English.</summary>
    public static void Load(AppPaths paths, string wanted)
    {
        string code = wanted.Length > 0 ? wanted : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (!Code().IsMatch(code) || code.Equals("en", StringComparison.OrdinalIgnoreCase))
        {
            Localization.Use("", new Dictionary<string, string>());
            return;
        }
        foreach (string folder in Folders(paths))
        {
            string file = Path.Combine(folder, code + ".json");
            if (File.Exists(file) && new FileInfo(file).Length < 2 * 1024 * 1024 &&
                Localization.Parse(File.ReadAllText(file)) is IReadOnlyDictionary<string, string> map)
            {
                Localization.Use(code, map);
                return;
            }
        }
        // Built into the program (translations from the repository).
        using Stream? embedded = typeof(Languages).Assembly.GetManifestResourceStream($"lang.{code}.json");
        if (embedded is not null && embedded.Length < 2 * 1024 * 1024 &&
            Localization.Parse(new StreamReader(embedded).ReadToEnd()) is IReadOnlyDictionary<string, string> builtIn)
        {
            Localization.Use(code, builtIn);
            return;
        }
        Localization.Use("", new Dictionary<string, string>());
    }

    private static IEnumerable<string> Folders(AppPaths paths)
    {
        if (Path.GetDirectoryName(Environment.ProcessPath) is string exeDir)
        {
            yield return Path.Combine(exeDir, "lang");
        }
        yield return Path.Combine(paths.DataFolder, "lang");
    }

    [GeneratedRegex("^[a-z]{2,3}(-[A-Za-z]{2,4})?$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Code();
}
