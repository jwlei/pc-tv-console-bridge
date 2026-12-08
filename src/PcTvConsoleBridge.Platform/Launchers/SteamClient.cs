using System.Diagnostics;
using PcTvConsoleBridge.Platform.Processes;

namespace PcTvConsoleBridge.Platform.Launchers;

/// <summary>The Steam client itself (not Big Picture): when it started, and a restart into the tray.</summary>
public static class SteamClient
{
    public const string Exe = "steam.exe";
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(30);

    public static DateTime? StartedAt() => SafeProcess.StartedAt(Exe);

    /// <summary>"steam.exe -shutdown" (Steam closes itself cleanly), waits until it is gone, then "steam.exe -silent"
    /// (starts in the tray, no window). False when Steam didn't close in time or couldn't start again.</summary>
    public static async Task<bool> RestartAsync(string steamExe, CancellationToken cancel)
    {
        if (!SafeProcess.Start(steamExe, ["-shutdown"]))
        {
            return false;
        }
        var sw = Stopwatch.StartNew();
        while (SafeProcess.IsRunning(Exe))
        {
            if (sw.Elapsed > ShutdownTimeout)
            {
                return false;
            }
            await Task.Delay(500, cancel).ConfigureAwait(false);
        }
        return SafeProcess.Start(steamExe, ["-silent"]);
    }
}
