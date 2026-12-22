using System.Diagnostics;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Processes;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.Platform.Launchers;

/// <summary>
/// Any other full-screen launcher (LaunchBox Big Box, ES-DE, Pegasus, …): started with its program and arguments,
/// brought to the front when it already runs, moved to the TV when it opens elsewhere, and (optionally) closed when
/// the TV leaves the PC.
/// </summary>
public sealed class CustomHome(CustomLauncherSettings settings, Action<string> log) : IConsoleHome
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(15);
    private readonly WindowReader _reader = new();

    public string Name => CustomHomeRules.DisplayName(settings);
    public bool MovesByRestart => false;

    private string ExeName => WindowInfo.ExeNameOf(settings.ExePath);

    public bool IsMainWindow(WindowInfo w) => CustomHomeRules.IsMain(w, settings);
    public bool IsOverlay(WindowInfo w) => false;

    public IReadOnlyList<WindowInfo> SatelliteWindows(IReadOnlyList<WindowInfo> all, ScreenLayout layout, bool gameOnTv) =>
        CustomHomeRules.SatelliteWindows(all, layout, gameOnTv, settings);

    public WindowInfo? MainWindowOffTv(IReadOnlyList<WindowInfo> all, ScreenLayout layout) =>
        HomeWindowRules.MainWindowOffTv(all, layout, IsMainWindow);

    public bool IsRunning() => settings.ExePath.Length > 0 && SafeProcess.IsRunning(ExeName);

    public Task<bool> OpenAsync(TvScreenSpot tv, CancellationToken cancel)
    {
        if (IsRunning())
        {
            WindowInfo? main = _reader.ReadAll(ScreenReader.Read()).FirstOrDefault(IsMainWindow);
            if (main is not null)
            {
                WindowCommands.Activate(main.Handle);
            }
            return Task.FromResult(false);
        }
        if (!SafeProcess.Start(settings.ExePath, settings.Arguments))
        {
            log($"couldn't start {settings.ExePath} ({SafeProcess.CheckExe(settings.ExePath) ?? "start failed"})");
            return Task.FromResult(false);
        }
        return Task.FromResult(true);
    }

    public async Task<bool> RestartAsync(Func<TvScreenSpot> tv, Func<bool> stillWanted, CancellationToken cancel)
    {
        if (!await CloseAsync(cancel).ConfigureAwait(false))
        {
            return false;
        }
        if (stillWanted())
        {
            await OpenAsync(tv(), cancel).ConfigureAwait(false);
        }
        return true;
    }

    public async Task CloseToBackgroundAsync(Func<bool> stillWanted, CancellationToken cancel)
    {
        if (!settings.CloseWhenTvLeaves)
        {
            log($"{Name} left running (Settings → Console home)");
            return;
        }
        log(await CloseAsync(cancel).ConfigureAwait(false) ? $"{Name} closed" : $"{Name} didn't close within 15 s");
    }

    public void AfterStopped(TvScreenSpot tv)
    {
        // Nothing to prepare: it is moved to the TV when it opens.
    }

    private async Task<bool> CloseAsync(CancellationToken cancel)
    {
        foreach (WindowInfo w in _reader.ReadAll(ScreenReader.Read()).Where(w => CustomHomeRules.Belongs(w, settings) && w.IsMainWindow))
        {
            WindowCommands.Close(w.Handle);
        }
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < CloseTimeout)
        {
            if (!IsRunning())
            {
                return true;
            }
            await Task.Delay(250, cancel).ConfigureAwait(false);
        }
        return !IsRunning();
    }
}
