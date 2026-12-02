using System.Net;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Processes;

namespace PcTvConsoleBridge.Platform.Tv;

/// <summary>One look at the TV for "Learn PC input": the app in front and its secure settings.</summary>
public sealed record TvSnapshot(bool Reached, string Front, string Settings, string Problem);

/// <summary>Helpers for setting up ADB: finding adb.exe, and read-only snapshots of the TV.</summary>
public static class AdbTools
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    /// <summary>Where platform-tools usually end up (Android Studio, winget, Scoop, Chocolatey, a plain unzip), plus PATH.</summary>
    public static string? FindAdb()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var candidates = new List<string>
        {
            Path.Combine(local, "Android", "Sdk", "platform-tools", "adb.exe"),
            Path.Combine(user, "scoop", "apps", "adb", "current", "platform-tools", "adb.exe"),
            @"C:\ProgramData\chocolatey\lib\adb\tools\platform-tools\adb.exe",
            @"C:\platform-tools\adb.exe",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "platform-tools", "adb.exe"),
        };
        string winget = Path.Combine(local, "Microsoft", "WinGet", "Packages");
        if (Directory.Exists(winget))
        {
            candidates.AddRange(Directory.EnumerateDirectories(winget, "Google.PlatformTools*")
                .Select(d => Path.Combine(d, "platform-tools", "adb.exe")));
        }
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                if (Path.IsPathFullyQualified(dir))
                {
                    candidates.Add(Path.Combine(dir, "adb.exe"));
                }
            }
            catch (ArgumentException)
            {
            }
        }
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>Asks the TV (read-only) what is in front and lists its secure settings. Connects first if needed.</summary>
    public static async Task<TvSnapshot> SnapshotAsync(TvSettings tv, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(tv);
        if (SafeProcess.CheckExe(tv.AdbPath) is string problem)
        {
            return new TvSnapshot(false, "", "", "adb.exe: " + problem);
        }
        IPAddress? ip = await new TvAddress(tv.Host, tv.FallbackIp).GetAsync(cancel).ConfigureAwait(false);
        if (ip is null)
        {
            return new TvSnapshot(false, "", "", "The TV's name or address isn't set or can't be found.");
        }
        string target = $"{ip}:{tv.AdbPort}";
        await Run(tv.AdbPath, ["connect", target], cancel).ConfigureAwait(false);
        ProcessResult front = await Run(tv.AdbPath, ["-s", target, "shell", "dumpsys activity activities | grep -m1 topResumedActivity"], cancel).ConfigureAwait(false);
        if (front.TimedOut || Core.Tv.AdbTvOutput.IsConnectionError(front.Output))
        {
            string hint = front.Output.Contains("unauthorized", StringComparison.OrdinalIgnoreCase)
                ? "The TV hasn't allowed this PC yet: accept the \"Allow USB debugging\" question on the TV, then try again."
                : "Couldn't reach the TV over ADB. Is network debugging on, and is the TV on?";
            return new TvSnapshot(false, "", "", hint);
        }
        ProcessResult settings = await Run(tv.AdbPath, ["-s", target, "shell", "settings list secure"], cancel).ConfigureAwait(false);
        return new TvSnapshot(true, front.Output, settings.Output, "");
    }

    private static Task<ProcessResult> Run(string adb, string[] args, CancellationToken cancel) =>
        Task.Run(() => SafeProcess.Run(adb, args, Timeout, cancel), cancel);
}
