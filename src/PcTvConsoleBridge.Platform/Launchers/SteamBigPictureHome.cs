using System.Diagnostics;
using Microsoft.Win32;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Processes;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.Platform.Launchers;

/// <summary>
/// Steam Big Picture as the console home. "steam.exe steam://open/bigpicture" starts Steam if needed and opens Big
/// Picture (or brings it to the front); "steam://close/bigpicture" closes it and leaves Steam in the tray. Big Picture
/// opens on whatever screen it likes: the app moves its window to the TV.
/// </summary>
public sealed class SteamBigPictureHome(SteamSettings settings, Action<string> log) : IConsoleHome
{
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(15);
    private readonly WindowReader _reader = new();

    public string Name => "Steam Big Picture";
    public bool MovesByRestart => false;

    /// <summary>The configured steam.exe, else the one Steam's setup registered. Null when Steam isn't found.</summary>
    public static string? FindSteamExe(string configured)
    {
        if (configured.Length > 0)
        {
            return configured;
        }
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        string? path = SteamBigPictureRules.NormalizeSteamExe(key?.GetValue("SteamExe") as string);
        return path is not null && File.Exists(path) ? path : null;
    }

    public bool IsMainWindow(WindowInfo w) => SteamBigPictureRules.IsMain(w);
    public bool IsOverlay(WindowInfo w) => false;

    public IReadOnlyList<WindowInfo> SatelliteWindows(IReadOnlyList<WindowInfo> all, ScreenLayout layout, bool gameOnTv) => [];

    public WindowInfo? MainWindowOffTv(IReadOnlyList<WindowInfo> all, ScreenLayout layout) =>
        HomeWindowRules.MainWindowOffTv(all, layout, SteamBigPictureRules.IsMain);

    /// <summary>Big Picture is open (Steam itself running in the tray doesn't count). Asked every few seconds on the UI
    /// thread, so only Steam's own window class is read, not every window.</summary>
    public bool IsRunning() =>
        SafeProcess.IsRunning(SteamBigPictureRules.WebHelperExe)
        && _reader.ReadClass(ScreenReader.Read(), SteamBigPictureRules.WindowClass).Any(SteamBigPictureRules.IsMain);

    public Task<bool> OpenAsync(TvScreenSpot tv, CancellationToken cancel)
    {
        bool starting = !IsRunning();
        return Task.FromResult(Send(SteamBigPictureRules.OpenLink) && starting);
    }

    public async Task<bool> RestartAsync(Func<TvScreenSpot> tv, Func<bool> stillWanted, CancellationToken cancel)
    {
        await CloseToBackgroundAsync(stillWanted, cancel).ConfigureAwait(false);
        return !stillWanted() || await OpenAsync(tv(), cancel).ConfigureAwait(false) || IsRunning();
    }

    public async Task CloseToBackgroundAsync(Func<bool> stillWanted, CancellationToken cancel)
    {
        if (!IsRunning() || !Send(SteamBigPictureRules.CloseLink))
        {
            return;
        }
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < CloseTimeout)
        {
            await Task.Delay(500, cancel).ConfigureAwait(false);
            if (!IsRunning())
            {
                log("Steam Big Picture closed, Steam left in the tray");
                return;
            }
        }
        log("Steam Big Picture didn't close within 15 s");
    }

    public void AfterStopped(TvScreenSpot tv)
    {
        // Nothing to prepare: Big Picture is moved to the TV when it opens.
    }

    private bool Send(string link)
    {
        string? steam = FindSteamExe(settings.ExePath);
        if (steam is null)
        {
            log("Steam isn't installed (steam.exe not found): set its path in Settings → Console home");
            return false;
        }
        if (!SafeProcess.Start(steam, [link]))
        {
            log($"couldn't start {steam} ({SafeProcess.CheckExe(steam) ?? "start failed"})");
            return false;
        }
        return true;
    }
}
