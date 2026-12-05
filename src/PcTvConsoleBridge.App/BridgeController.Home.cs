using System.Windows.Threading;
using PcTvConsoleBridge.App.Ui;
using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Placement;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.App;

/// <summary>The console home (open, keep on the TV, send to the background), its loading screens, and the way back
/// to it after a game.</summary>
internal sealed partial class BridgeController
{
    private IConsoleHome? _home;
    private TvSplashWindow? _splash;
    private bool _homeWasRunning;
    private TimeSpan? _lastHomeRestart;
    private bool _homeBusy;
    private bool _splashFailed;

    // ---------- console home ----------

    private int TvScreenIndex() => ScreenReader.Read().IndexOf(_settings.Tv.ScreenId);

    private static readonly TimeSpan ScreensSettleTimeout = TimeSpan.FromSeconds(8);

    /// <summary>Completes when the screens are ready after TV mode changed the displays (never faults).</summary>
    private Task _screensReady = Task.CompletedTask;

    /// <summary>TV mode just changed the displays: Windows keeps rearranging the screens for a moment after that.
    /// Waits until the TV is in its new place and the screen list has stopped changing, so the console home and
    /// the loading screen land on the TV (not on the screen that held the TV's place a moment ago).</summary>
    private async Task WaitForScreensAsync(bool tvMustBeMain)
    {
        var settle = new ScreenSettle(_settings.Tv.ScreenId, tvMustBeMain);
        TimeSpan started = Now;
        try
        {
            while (!settle.Update([.. ScreenReader.Read().Screens.Select(s => s.Screen)], Now))
            {
                if (Now - started > ScreensSettleTimeout)
                {
                    _log.Write($"the screens were still changing after {ScreensSettleTimeout.TotalSeconds:F0} s: going ahead");
                    return;
                }
                await Task.Delay(150, _stop.Token);
            }
            _log.Write($"screens ready after {(Now - started).TotalSeconds:F1} s");
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            InvalidateSnap();
        }
    }

    /// <summary>Start / switch / bring to the front. A real start shows the loading screen on the TV.</summary>
    private async Task OpenHomeAsync()
    {
        if (_home is null)
        {
            return;
        }
        if (_preview)
        {
            Act($"open {_home.Name} on the TV", () => { });
            return;
        }
        if (!_screensReady.IsCompleted)
        {
            await _screensReady;   // TV mode just made the TV the main display: start on the TV, not where it was
            if (!TvMode)
            {
                return;   // the TV left meanwhile
            }
        }
        bool starting = await _home.OpenAsync(TvScreenIndex(), _stop.Token);
        if (starting && TvMode)
        {
            ShowSplash(SplashMode.Start);
        }
    }

    /// <summary>TV left the PC: the console home goes back to the tray, unless a game runs (its playtime is counted).</summary>
    private async Task CloseHomeToBackgroundAsync()
    {
        if (_home is null || !_home.IsRunning())
        {
            return;
        }
        if (_rules.IsGameRunning(Snap().Windows))
        {
            _log.Write($"TV left the PC: {_home.Name} left open because a game is running");
            return;
        }
        _log.Write($"TV left the PC: sending {_home.Name} to the background");
        if (Act($"send {_home.Name} to the background", () => { }))
        {
            await RunHomeTask(() => _home.CloseToBackgroundAsync(_stop.Token));
        }
    }

    /// <summary>Every 2 s: keep the console home on the TV (moved there; Playnite: restarted, at most once a minute —
    /// its menus follow its own screen setting), and prepare its next start a few seconds after it closed.</summary>
    private void WatchHome()
    {
        if (_home is null)
        {
            return;
        }
        bool running = _home.IsRunning();
        if (running && TvMode && !_homeBusy && (_lastHomeRestart is null || Now - _lastHomeRestart.Value > TimeSpan.FromMinutes(1)))
        {
            (ScreenSnapshot screens, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
            WindowInfo? off = _home.MainWindowOffTv([.. windows.Where(w => !_movedByHand.Contains(w.Handle))], layout);
            if (off is not null && !_home.MovesByRestart)
            {
                if (MoveWindow(off, Side.Tv, screens, layout))
                {
                    _log.Write($"{_home.Name} opened on another screen ({off.ScreenId}): moved to the TV");
                }
            }
            else if (off is not null)
            {
                _lastHomeRestart = Now;
                _log.Write($"{_home.Name} opened on another screen ({off.ScreenId}): restarting it on the TV");
                _notify($"Moving {_home.Name} to the TV", $"Restarting {_home.Name} so its menus show on the TV too.", NotifyKind.Info);
                if (Act($"restart {_home.Name} on the TV", () => { }))
                {
                    _ = RunHomeTask(async () =>
                    {
                        if (!await _home.RestartAsync(TvScreenIndex(), _stop.Token))
                        {
                            _notify($"Couldn't restart {_home.Name}", $"Close {_home.Name} yourself; it will open on the TV next time.", NotifyKind.Warning);
                        }
                    });
                }
            }
        }
        if (!running && _homeWasRunning && !_preview)
        {
            _ = PrepareNextStartAsync();
        }
        _homeWasRunning = running;
    }

    private async Task PrepareNextStartAsync()
    {
        try
        {
            await Task.Delay(3000, _stop.Token);   // after it has saved its own settings
        }
        catch (OperationCanceledException)
        {
            return;
        }
        Guarded(() => _home?.AfterStopped(TvScreenIndex()));
    }

    private async Task RunHomeTask(Func<Task> work)
    {
        _homeBusy = true;
        try
        {
            await work();
        }
        catch (OperationCanceledException)
        {
        }
#pragma warning disable CA1031 // a failed start/close is logged; the app keeps running
        catch (Exception e)
#pragma warning restore CA1031
        {
            _log.Write("ERROR with the console home: " + e.Message);
        }
        finally
        {
            _homeBusy = false;
        }
    }

    /// <summary>Every 250 ms in TV mode: the console home's other windows (overlay, menus, game splash screens) go to
    /// the TV, each gets focus once (only the overlay while it is open), and the loading screen ends when the home
    /// appears.</summary>
    private void WatchHomeWindows()
    {
        if (_home is null || !TvMode)
        {
            return;
        }
        (ScreenSnapshot screens, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
        CheckSplash(layout, windows);
        if (layout.Tv is null)
        {
            return;
        }
        if (_focusedOnce.Count > 100)
        {
            _focusedOnce.Clear();
        }
        bool gameOnTv = _rules.IsGameOnTv(windows, layout);
        WindowInfo? overlay = windows.FirstOrDefault(_home.IsOverlay);
        foreach (WindowInfo w in _home.SatelliteWindows(windows, layout, gameOnTv))
        {
            if (SatellitePlacement.Target(w, layout) is ScreenRect target &&
                Act($"move {_home.Name}'s window of {w.ExeName} to the TV", () => WindowMover.SetBounds(w.Handle, target)))
            {
                _log.Write($"{_home.Name} window of {w.ExeName} opened on another screen: moved to the TV");
            }
            if (_focusedOnce.Add(w.Handle) && (overlay is null || overlay.Handle == w.Handle))
            {
                Act($"focus {_home.Name}'s window of {w.ExeName}", () => WindowCommands.Activate(w.Handle));
            }
        }
    }

    // ---------- loading screens ----------

    private enum SplashMode
    {
        Start,
        Return,
    }

    private static readonly TimeSpan ReturnSplashTimeout = TimeSpan.FromSeconds(20);
    private SplashMode _splashMode;

    /// <summary>The loading screen is up (read by the controller loop: B / ○ closes it).</summary>
    private volatile bool _splashUp;

    /// <summary>B / ○ while the loading screen is up: the way out when the console home doesn't come.</summary>
    private void CloseSplashByController()
    {
        if (_splash is { IsVisible: true })
        {
            _splash.HideNow();
            _log.Write("loading screen closed with B / ○");
        }
    }

    /// <summary>"Starting Playnite" (a real start) or "Back to Playnite" (a game on the TV just closed).</summary>
    private void ShowSplash(SplashMode mode)
    {
        if (_home is null)
        {
            return;
        }
        if (Layout().Tv is not DisplayScreen tv)
        {
            _log.Write("loading screen: Windows doesn't list the TV right now, so it isn't shown");
            return;
        }
        bool wanted = mode == SplashMode.Start ? _settings.Launcher.LoadingScreenOnStart : _settings.Launcher.LoadingScreenOnReturn;
        if (!wanted)
        {
            return;
        }
        if (_splash is null)
        {
            _splash = new TvSplashWindow();
            _splash.Hidden += (_, _) => _splashUp = false;
            _splash.ClosedByUser += (_, _) => _log.Write("loading screen closed with a click");
        }
        _splashFailed = false;
        _splashMode = mode;
        (string title, string sub) = LoadingScreenText.For(_settings.Launcher, mode == SplashMode.Start, _home.Name);
        AppState state = _stateStore.Load().Value;
        TimeSpan expected = LoadingEta.Expected(mode == SplashMode.Start ? state.HomeStartSeconds : state.HomeReturnSeconds, mode == SplashMode.Start);
        bool shown = _splash.ShowOn(tv.Bounds, title, sub, progress: true, expected);
        _splashUp = shown;
        _log.Write(shown
            ? $"loading screen ({(mode == SplashMode.Start ? "start" : "back from a game")}, expected {expected.TotalSeconds:F1} s) on the TV ({tv.Bounds.Width}x{tv.Bounds.Height} at {tv.Bounds.Left},{tv.Bounds.Top})"
            : "loading screen: Windows wouldn't place it exactly on the TV, so it isn't shown");
    }

    /// <summary>At once (TV mode off).</summary>
    private void HideSplash()
    {
        if (_splash is { IsVisible: true })
        {
            _splash.HideNow();
            _log.Write($"loading screen hidden after {(DateTime.UtcNow - _splash.ShownAt).TotalSeconds:F1} s");
        }
    }

    /// <summary>The console home is there: the loading screen fills its bar, waits for the home's first picture and
    /// fades out (no white frame, no hard cut).</summary>
    /// <param name="learn">The console home really appeared (not a timeout or another game): its time teaches the
    /// estimate for next time.</param>
    private void FadeOutSplash(bool learn = false)
    {
        if (_splash is { IsVisible: true, IsFinishing: false } splash)
        {
            TimeSpan took = DateTime.UtcNow - splash.ShownAt;
            if (learn && !_splashFailed)
            {
                LearnLoadTime(_splashMode, took);
            }
            splash.FinishAndFadeOut(() => _log.Write($"loading screen faded out after {took.TotalSeconds:F1} s"));
        }
    }

    private void LearnLoadTime(SplashMode mode, TimeSpan took)
    {
        try
        {
            AppState s = _stateStore.Load().Value;
            _stateStore.Save(mode == SplashMode.Start
                ? s with { HomeStartSeconds = LoadingEta.Add(s.HomeStartSeconds, took) }
                : s with { HomeReturnSeconds = LoadingEta.Add(s.HomeReturnSeconds, took) });
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            _log.Write("couldn't save state: " + e.Message);
        }
    }

    private void CheckSplash(ScreenLayout layout, IReadOnlyList<WindowInfo> windows)
    {
        if (_splash is not { IsVisible: true, IsFinishing: false } || _home is null)
        {
            return;
        }
        if (_splashMode == SplashMode.Return)
        {
            // Back to the console home: done when it is in front, when another game opens on the TV, or after 20 s.
            bool homeInFront = _windows.Read(Foreground.Window, ScreenReader.Read()) is WindowInfo fg && _home.IsMainWindow(fg);
            bool gameOnTv = _rules.IsGameOnTv(windows, layout);
            if (homeInFront || gameOnTv || DateTime.UtcNow - _splash.ShownAt > ReturnSplashTimeout)
            {
                FadeOutSplash(learn: homeInFront);
            }
            return;
        }
        if (windows.Any(w => _home.IsMainWindow(w) && w.IsVisible && !w.IsMinimized && layout.IsTv(w.ScreenId)))
        {
            FadeOutSplash(learn: true);
            return;
        }
        if (!_splashFailed && DateTime.UtcNow - _splash.ShownAt > SplashTimeout && layout.Tv is DisplayScreen tv)
        {
            _splashFailed = true;
            string? why = _home.StartProblem();
            _log.Write($"{_home.Name} didn't appear on the TV within {SplashTimeout.TotalSeconds:F0} s" + (why is null ? "" : ": " + why));
            _splash.ShowOn(tv.Bounds, $"{_home.Name} didn't start", why ?? "Press the Xbox button to try again", progress: false);
            _ = HideSplashLaterAsync(why is null ? 5000 : 12000);
        }
    }

    private async Task HideSplashLaterAsync(int milliseconds)
    {
        try
        {
            await Task.Delay(milliseconds, _stop.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        FadeOutSplash();
    }

    // ---------- back from a game ----------

    /// <summary>Game windows seen on the TV (window → process), to notice when a game closes.</summary>
    private readonly Dictionary<nint, int> _gameWindowsOnTv = [];
    private GameLaunchers _launchers = new([]);
    private TimeSpan? _launcherPidsCheckedAt;

    /// <summary>A game window on the TV closed. If the game is gone and the console home will come back, cover the
    /// gap (the bare desktop) with the "Back to …" loading screen.</summary>
    private async void OnGameWindowClosed(int pid)
    {
        try
        {
            await Task.Delay(400, _stop.Token);   // let the console home come forward by itself first
        }
        catch (OperationCanceledException)
        {
            return;
        }
        Guarded(() =>
        {
            CloseFinishedLaunchers(Snap().Windows);   // the game's launcher is still open: it goes too
            if (!TvMode || _home is null || !_home.IsRunning() || _gameWindowsOnTv.ContainsValue(pid))
            {
                return;   // not in TV mode, nothing to return to, or the game still has a window on the TV
            }
            (ScreenSnapshot screens, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
            if (_rules.IsGameOnTv(windows, layout))
            {
                return;   // another game is on the TV
            }
            if (_windows.Read(Foreground.Window, screens) is WindowInfo fg && _home.IsMainWindow(fg))
            {
                return;   // already back: nothing to cover
            }
            _log.Write($"a game on the TV closed: back to {_home.Name}");
            ShowSplash(SplashMode.Return);
        });
    }
}
