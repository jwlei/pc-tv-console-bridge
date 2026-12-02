using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Diagnostics;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Screens;

namespace PcTvConsoleBridge.App;

/// <summary>Settings export/import, the bug-report file, and the (opt-in) update check.</summary>
internal static class SupportTools
{
    private static readonly HttpClient Http = CreateHttp();

    public static string Version => typeof(SupportTools).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";

    /// <summary>Copies settings.json to <paramref name="target"/>. Returns a message for the user.</summary>
    public static string Export(AppPaths paths, string target)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!File.Exists(paths.SettingsFile))
        {
            return "There are no saved settings yet.";
        }
        File.Copy(paths.SettingsFile, target, overwrite: true);
        return $"Saved to {target}. It contains your TV's address; keep it private.";
    }

    /// <summary>Reads settings from <paramref name="source"/> (older versions are upgraded). Returns the settings, or
    /// null and why not.</summary>
    public static (AppSettings? Settings, string Message) Import(string source)
    {
        string temp = Path.Combine(Path.GetTempPath(), $"pctv-import-{Guid.NewGuid():N}.json");
        try
        {
            File.Copy(source, temp);
            (AppSettings s, LoadOutcome o) = SettingsStore.Open(temp).Load();
            if (o is LoadOutcome.Corrupt or LoadOutcome.Missing)
            {
                return (null, "That file isn't a settings file from this app.");
            }
            IReadOnlyList<string> problems = SettingsValidator.Validate(s);
            return problems.Count > 0 ? (null, "Not imported: " + problems[0]) : (s, "Settings imported.");
        }
        finally
        {
            foreach (string f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(temp) + "*"))
            {
                File.Delete(f);
            }
        }
    }

    /// <summary>A zip for a bug report: self-test, logs and settings, with personal details removed.</summary>
    public static string SaveBugReport(AppPaths paths, AppSettings settings, string target)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(settings);
        var redactor = new Redactor(
            [settings.Tv.Host, settings.Tv.FallbackIp, Environment.MachineName],
            ScreenReader.Read().Screens.Select(s => s.Screen.HardwareId).Append(settings.Tv.ScreenId).Append(settings.Desk.MainScreenId),
            [settings.Tv.LgClientKey, settings.Tv.LgCertificate],
            Environment.UserName);
        if (File.Exists(target))
        {
            File.Delete(target);
        }
        using ZipArchive zip = ZipFile.Open(target, ZipArchiveMode.Create);
        Add(zip, "about.txt", $"PC-TV Console Bridge {Version}\nWindows {Environment.OSVersion.Version}\n" +
                              "Replaced before saving: IP and network addresses, the TV's name, screen IDs, your user name, " +
                              "window titles and keys. Kept (needed to find problems): program names and folder paths.\n");
        Add(zip, "selftest.txt", redactor.Clean(SelfTest.Run(paths)));
        if (File.Exists(paths.SettingsFile))
        {
            Add(zip, "settings.json", redactor.CleanSettings(File.ReadAllText(paths.SettingsFile)));
        }
        string logs = Path.GetDirectoryName(paths.LogFile)!;
        foreach (string log in Directory.Exists(logs) ? Directory.GetFiles(logs, "*.log") : [])
        {
            using var reader = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            Add(zip, "logs/" + Path.GetFileName(log), redactor.Clean(reader.ReadToEnd()));
        }
        return $"Saved to {target}. Personal details were removed; have a look before you share it.";
    }

    private static void Add(ZipArchive zip, string name, string text)
    {
        using Stream s = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        s.Write(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>Asks GitHub for the latest release. Null when there's nothing newer or no answer.</summary>
    public static async Task<(Version Version, string Url)?> CheckForUpdateAsync(CancellationToken cancel)
    {
        try
        {
            string json = await Http.GetStringAsync(new Uri(UpdateCheck.ReleasesApi), cancel).ConfigureAwait(false);
            if (UpdateCheck.Parse(json) is { } latest && System.Version.TryParse(Version, out Version? current) &&
                UpdateCheck.IsNewer(latest.Version, current))
            {
                return latest;
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !cancel.IsCancellationRequested)
        {
            // Offline or GitHub unreachable: try again next time.
        }
        return null;
    }

    private static HttpClient CreateHttp()
    {
        // A generic product name only: nothing about the user or their PC is sent.
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("PcTvConsoleBridge-UpdateCheck");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return http;
    }
}
