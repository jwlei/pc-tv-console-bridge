using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Platform.Launchers;
using PcTvConsoleBridge.Platform.Processes;

namespace PcTvConsoleBridge.App;

/// <summary>
/// Programs started while the app had the TV as Windows' main display can keep the TV's scaling after the layout is
/// back (<see cref="TvMainScale"/>). Steam does: started by a game launch in TV mode, it stays 3× too big at the desk
/// and its windows no longer fit a desk screen (snapping tools can't place them). So Steam is started in the tray
/// before the TV becomes the main display; if it still started while the TV was main (it updated itself, say), the
/// app offers to restart it when TV mode turns off.
/// </summary>
internal sealed partial class BridgeController
{
    /// <summary>steam.exe when TV mode is about to make the TV the main display and Steam isn't running yet (it is
    /// started first, at the desk's scaling: <see cref="SteamFirst"/>); else null.</summary>
    private string? SteamToStartFirst()
    {
        if (!_display.WillMakeTvMain || (Layout().Tv is null && !_display.TvDisconnected))
        {
            return null;
        }
        string? exe = SteamBigPictureHome.FindSteamExe(_settings.Launcher.Steam.ExePath);
        return SteamFirst.ShouldStart(tvBecomesMain: true, exe is not null, SafeProcess.IsRunning(SteamClient.Exe)) ? exe : null;
    }

    /// <summary>Starts Steam in the tray, waits until it has read the desk's scaling (at most
    /// <see cref="SteamFirst.Timeout"/>), then applies TV mode's display options. Never faults.</summary>
    private async Task StartSteamThenApplyAsync(string steamExe)
    {
        _log.Write("starting Steam in the tray before the TV becomes the main display (so it keeps the desk's scaling)");
        if (SafeProcess.Start(steamExe, ["-silent"]))
        {
            TimeSpan started = Now;
            TimeSpan? seen = null;
            try
            {
                while (!SteamFirst.DoneWaiting(Now - started, seen))
                {
                    await Task.Delay(250, _stop.Token);
                    if (seen is null && await Task.Run(() => SafeProcess.IsRunning(SteamBigPictureRules.WebHelperExe)))
                    {
                        seen = Now - started;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return;   // exiting
            }
            _log.Write(seen is null
                ? $"Steam wasn't up after {SteamFirst.Timeout.TotalSeconds:F0} s: going ahead"
                : $"Steam is up after {(Now - started).TotalSeconds:F1} s");
        }
        else
        {
            _log.Write("couldn't start Steam first");
        }
        if (!TvMode)
        {
            return;   // the TV left meanwhile
        }
        Task settled = Task.CompletedTask;
        Guarded(() => settled = ApplyDisplayOptionsNow(), "display options");
        await settled;   // never _screensReady: that is this very task, and waiting for itself would never end
    }

    /// <summary>The user's layout is back: ask about programs that started at the TV's scaling meanwhile.</summary>
    private void CheckTvScaleLeftovers()
    {
        if (_display.TakeTvMainPeriod() is TvMainPeriod period && !_preview)
        {
            _ = CheckSteamScaleAsync(period);
        }
    }

    private async Task CheckSteamScaleAsync(TvMainPeriod period)
    {
        DateTime? started = await Task.Run(SteamClient.StartedAt);
        if (!TvMainScale.StartedDuring(started, period))
        {
            return;
        }
        _log.Write("steam.exe started while the TV was the main display: it keeps the TV's scaling until it restarts");
        Ask(new UserQuestion("tv scale|steam", "restart Steam (started at the TV's scaling)", "Restart Steam?",
            "Steam started while the TV was the main display, so it stays drawn at the TV's size on your desk screens " +
            "until it restarts. It restarts in the tray.",
            [
                ("Not now", () => _log.Write("Steam: you chose not to restart it now")),
                ("Restart Steam", () => _ = RestartSteamAsync()),
            ]));
    }

    private async Task RestartSteamAsync()
    {
        if (TvMode || GameRunningNow())
        {
            _notify("Steam not restarted", "A game or TV mode is running. Restart Steam yourself when you're done.", NotifyKind.Info);
            return;
        }
        string? exe = SteamBigPictureHome.FindSteamExe(_settings.Launcher.Steam.ExePath);
        bool ok = exe is not null && await SteamClient.RestartAsync(exe, _stop.Token);
        _log.Write(ok ? "Steam restarted (it had the TV's scaling)" : "couldn't restart Steam");
        if (!ok)
        {
            _notify("Couldn't restart Steam", "Close Steam yourself and start it again.", NotifyKind.Warning);
        }
    }
}
