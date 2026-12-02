using System.IO;
using System.Security;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform;
using PcTvConsoleBridge.Platform.Audio;
using PcTvConsoleBridge.Platform.Games;
using PcTvConsoleBridge.Platform.Processes;

namespace PcTvConsoleBridge.App;

/// <summary>
/// Takes back what the app changed outside its own folder: the start-with-Windows entry, the full-resolution setting
/// it gave games, the per-program sound outputs, adb's background service, and (optionally) its own settings and logs.
/// Used by Settings → General → "Undo all changes" and by "--uninstall". The running copy must be closed first.
/// </summary>
internal static class UndoChanges
{
    /// <param name="resetSound">Clear every program's own sound output (Windows' Reset button), so games the app
    /// sent to the TV play on the default output again, also those that aren't running.</param>
    /// <param name="deleteData">Delete settings, state and logs too.</param>
    /// <returns>What was done, one line each.</returns>
    public static IReadOnlyList<string> Run(AppPaths paths, bool resetSound, bool deleteData)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var report = new List<string>();
        AppSettings settings = SettingsStore.Open(paths.SettingsFile).Load().Value;
        var stateStore = new JsonFileStore<AppState>(paths.StateFile);
        AppState state = stateStore.Load().Value;

        Try(report, "start with Windows", () => StartupRegistration.Remove() ? "removed" : "wasn't set");

        Try(report, "full resolution", () =>
        {
            int removed = 0;
            foreach (string exe in state.FullResolutionExes)
            {
                DpiCompat.RemoveFullResolutionFlag(exe);
                removed++;
            }
            stateStore.Save(state with { FullResolutionExes = [] });
            return removed == 0 ? "no game had it" : $"setting removed from {removed} game(s)";
        });

        if (resetSound)
        {
            Try(report, "sound outputs", () =>
            {
                using var router = new NativeAppAudioRouter();
                return router.Problem is string problem ? $"couldn't reset ({problem})"
                    : router.ClearAllRoutes() ? "every program plays on Windows' default output again"
                    : $"Windows refused (0x{router.LastResult:X8}); use Settings → System → Sound → Volume mixer → Reset";
            });
        }
        else if (state.SoundOnTv.Count > 0)
        {
            report.Add($"sound outputs: left as they are ({state.SoundOnTv.Count} program(s) may still play on the TV)");
        }

        if (SafeProcess.CheckExe(settings.Tv.AdbPath) is null)
        {
            Try(report, "adb", () => SafeProcess.Run(settings.Tv.AdbPath, ["kill-server"], TimeSpan.FromSeconds(5)).ExitCode == 0
                ? "background service stopped" : "background service wasn't running");
        }

        if (deleteData)
        {
            Try(report, "settings and logs", () =>
            {
                if (!Directory.Exists(paths.DataFolder))
                {
                    return "nothing to delete";
                }
                Directory.Delete(paths.DataFolder, recursive: true);
                return $"deleted ({paths.DataFolder})";
            });
        }
        else
        {
            report.Add($"settings and logs: kept ({paths.DataFolder})");
        }
        report.Add("not undone: Playnite's own Fullscreen screen and filter settings, and the TV's ADB permission " +
                   "(TV → Developer options → revoke debugging authorisations)");
        return report;
    }

    private static void Try(List<string> report, string what, Func<string> action)
    {
        try
        {
            report.Add($"{what}: {action()}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException)
        {
            report.Add($"{what}: failed ({e.Message})");
        }
    }

    /// <summary>For the log: one short phrase per step.</summary>
    public static string Summary(IReadOnlyList<string> report) => string.Join("; ", report.Select(l => l.Split(" (")[0]));
}
