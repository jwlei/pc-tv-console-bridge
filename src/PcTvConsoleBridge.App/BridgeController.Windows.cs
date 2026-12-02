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

/// <summary>Windows and the console home: games to the TV, everything back when TV mode ends, the console home's own
/// windows, keeping the TV game active, and the "move this window" hotkey.</summary>
internal sealed partial class BridgeController
{
    private static readonly TimeSpan SplashTimeout = TimeSpan.FromSeconds(60);
    private static readonly int[] NewWindowChecksMs = [300, 2000, 5000];   // programs reposition themselves while starting

    private readonly HashSet<nint> _movedByHand = [];
    private readonly HashSet<nint> _reported = [];
    private readonly HashSet<nint> _focusedOnce = [];
    private readonly HashSet<nint> _pendingNew = [];
    private readonly List<DispatcherTimer> _timers = [];
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1859", Justification = "Steam Big Picture and custom profiles join in phase 6.")]
    private IConsoleHome? _home;
    private WindowEvents? _events;
    private TvSplashWindow? _splash;
    private bool _homeWasRunning;
    private TimeSpan? _lastHomeRestart;
    private bool _homeBusy;
    private bool _splashFailed;

    private void StartWindowWatchers()
    {
        // Window events do most of the work; these regular checks are the safety net.
        Every(TimeSpan.FromSeconds(2), PullGamesToTv);
        Every(TimeSpan.FromSeconds(1), WatchHomeWindows);
        Every(TimeSpan.FromMilliseconds(250), () =>
        {
            if (_splash is { IsVisible: true })   // only while a loading screen is up: end it the moment the home appears
            {
                (_, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
                CheckSplash(layout, windows);
            }
        });
        Every(TimeSpan.FromSeconds(2), WatchHome);
        Every(TimeSpan.FromSeconds(1), () => SyncSound(force: false));
        Every(TimeSpan.FromSeconds(1), CheckSoundMoves);
        try
        {
            _events = new WindowEvents();
            _events.WindowShown += (_, h) => OnWindowShown(h);
            _events.WindowDestroyed += (_, h) => Forget(h);
            _events.ForegroundChanged += (_, h) => OnForegroundChanged(h);
            _events.WindowMoved += (_, h) => OnWindowMoved(h);
        }
        catch (InvalidOperationException e)
        {
            _log.Write("couldn't watch new windows: " + e.Message);
        }
    }

    private void StopWindowWatchers()
    {
        foreach (DispatcherTimer t in _timers)
        {
            t.Stop();
        }
        _events?.Dispose();
    }

    private void Every(TimeSpan interval, Action tick)
    {
        var t = new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = interval };
        t.Tick += (_, _) =>
        {
            if (!Paused)
            {
                Guarded(tick);
            }
        };
        t.Start();
        _timers.Add(t);
    }

    /// <summary>A failing check is logged (at most once a minute per kind) and the watchers keep running.</summary>
    private void Guarded(Action action)
    {
        try
        {
            action();
        }
#pragma warning disable CA1031 // watchers must survive anything (windows close mid-check, etc.)
        catch (Exception e)
#pragma warning restore CA1031
        {
            string key = "error:" + action.Method.Name;
            if (!_wouldLogged.TryGetValue(key, out DateTime at) || DateTime.UtcNow - at > TimeSpan.FromMinutes(1))
            {
                _wouldLogged[key] = DateTime.UtcNow;
                _log.Write($"ERROR in {action.Method.Name} (kept running): {e.Message}");
            }
        }
    }

    private bool IsHomeMain(WindowInfo w) => _home?.IsMainWindow(w) ?? false;

    private bool OverlayOpen(IReadOnlyList<WindowInfo> windows) => _home is not null && windows.Any(_home.IsOverlay);

    // ---------- moving ----------

    /// <summary>To its remembered spot on that side, else centred/filled on the TV or main desk screen.</summary>
    private bool MoveWindow(WindowInfo w, Side side, ScreenSnapshot screens, ScreenLayout layout)
    {
        MoveResult r = MovePlanner.Plan(w, side, layout, _placements);
        if (r.Plan is MovePlan.CannotMove)
        {
            return false;
        }
        bool done = false;
        Act($"move {w.ExeName} to the {(side == Side.Tv ? "TV" : "desk")}", () => done = WindowMover.Apply(w, r.Plan, screens));
        return done || _preview;
    }

    /// <summary>TV mode off: everything on the TV back to its desk spot (minimised ones too). The console home's main
    /// window is left alone (it is closed to the tray separately).</summary>
    private int MoveTvWindowsToDesk()
    {
        (ScreenSnapshot screens, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
        if (layout.Tv is null)
        {
            return 0;
        }
        int moved = 0;
        foreach (WindowInfo w in WindowRules.WindowsToReturnToDesk(windows, layout, IsHomeMain))
        {
            if (MoveWindow(w, Side.Desk, screens, layout))
            {
                moved++;
            }
        }
        if (moved > 0)
        {
            _log.Write($"TV mode off: {moved} window(s) moved back to the desk");
        }
        return moved;
    }

    /// <summary>Every 750 ms in TV mode: game and emulator windows that aren't on the TV go there (emulators open
    /// their game window late, or move it back to where it was last time). Never while the overlay is open.</summary>
    private void PullGamesToTv()
    {
        if (!TvMode)
        {
            return;
        }
        (ScreenSnapshot screens, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
        if (layout.Tv is null || OverlayOpen(windows))
        {
            return;
        }
        foreach (WindowInfo w in windows)
        {
            bool onTv = layout.IsTv(w.ScreenId);
            if (_rules.ShouldPullToTv(w, layout, TvMode, false, _movedByHand.Contains(w.Handle)) && MoveWindow(w, Side.Tv, screens, layout))
            {
                onTv = true;
                if (_reported.Add(w.Handle))
                {
                    _log.Write($"game/emulator window of {w.ExeName} moved to the TV");
                }
            }
            if (onTv && w.IsMainWindow && !w.IsMinimized && _rules.Games.IsGame(w.ExePath))
            {
                EnsureFullResolution(w, screens);
                _gameWindowsOnTv[w.Handle] = w.ProcessId;
                _launchers.Seen(w);
            }
        }
        CloseFinishedLaunchers(windows);
    }

    /// <summary>Games' own launchers that came back after their game closed: closed, so the console home returns.</summary>
    private void CloseFinishedLaunchers(IReadOnlyList<WindowInfo> windows)
    {
        if (!TvMode)
        {
            return;
        }
        foreach (WindowInfo w in _launchers.ToClose(windows, Now))
        {
            _log.Write($"{w.ExeName} (a game's launcher) came back after its game closed: closing it");
            Act($"close the launcher {w.ExeName}", () => WindowCommands.Close(w.Handle));
        }
        if (_launcherPidsCheckedAt is null || Now - _launcherPidsCheckedAt.Value > TimeSpan.FromSeconds(30))
        {
            _launcherPidsCheckedAt = Now;
            _launchers.ForgetExcept(windows.Select(w => w.ProcessId).ToHashSet());
        }
    }

    // ---------- new windows, closed windows, focus ----------

    private async void OnWindowShown(nint hwnd)
    {
        if (Paused)
        {
            return;
        }
        if (!_pendingNew.Add(hwnd))
        {
            return;
        }
        Guarded(WatchHomeWindows);   // a menu, dialog or the overlay of the console home: to the TV at once
        try
        {
            int waited = 0;
            foreach (int at in NewWindowChecksMs)
            {
                await Task.Delay(at - waited, _stop.Token);
                waited = at;
                Guarded(() => CheckNewWindow(hwnd));
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _pendingNew.Remove(hwnd);
        }
    }

    /// <summary>TV mode on: games go to the TV. TV mode off: any new window that opens on the TV goes to the desk
    /// (programs like emulators remember the TV as their last spot, and the TV may be off).</summary>
    private void CheckNewWindow(nint hwnd)
    {
        ScreenSnapshot screens = ScreenReader.Read();
        ScreenLayout layout = screens.ToLayout(_settings.Tv.ScreenId, _settings.Desk.MainScreenId);
        if (_windows.Read(hwnd, screens) is not WindowInfo w || w.ProcessId == Environment.ProcessId)
        {
            return;
        }
        bool overlay = TvMode && OverlayOpen(Snap().Windows);
        switch (_rules.DecideNewWindow(w, layout, TvMode, overlay, _movedByHand.Contains(hwnd)))
        {
            case NewWindowAction.MoveToDesk:
                _log.Write($"TV mode off: a window of {w.ExeName} opened on the TV, moved to the desk");
                MoveWindow(w, Side.Desk, screens, layout);
                break;
            case NewWindowAction.MoveToTv:
                MoveWindow(w, Side.Tv, screens, layout);
                SyncSound(force: false);
                break;
        }
        CloseFinishedLaunchers(Snap().Windows);   // a launcher shown again after its game closed
    }

    private readonly Dictionary<nint, DateTime> _movedAt = [];
    private DispatcherTimer? _movedTimer;

    /// <summary>A window moved (a game or emulator putting itself back, an overlay positioning itself): check it shortly
    /// after the moving stops, instead of polling every window all the time.</summary>
    private void OnWindowMoved(nint hwnd)
    {
        if (Paused)
        {
            return;
        }
        if (!TvMode)
        {
            return;
        }
        _movedAt[hwnd] = DateTime.UtcNow;
        if (_movedTimer is null)
        {
            _movedTimer = new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = TimeSpan.FromMilliseconds(150) };
            _movedTimer.Tick += (_, _) => Guarded(CheckMovedWindows);
        }
        _movedTimer.Start();
    }

    private void CheckMovedWindows()
    {
        DateTime settled = DateTime.UtcNow - TimeSpan.FromMilliseconds(300);
        var ready = _movedAt.Where(kv => kv.Value <= settled).Select(kv => kv.Key).ToList();
        foreach (nint h in ready)
        {
            _movedAt.Remove(h);
        }
        if (_movedAt.Count == 0)
        {
            _movedTimer?.Stop();
        }
        if (ready.Count == 0 || !TvMode)
        {
            return;
        }
        (ScreenSnapshot screens, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
        if (layout.Tv is null || OverlayOpen(windows))
        {
            WatchHomeWindows();   // the overlay itself may be what moved
            return;
        }
        foreach (WindowInfo w in windows.Where(w => ready.Contains(w.Handle)))
        {
            if (_rules.ShouldPullToTv(w, layout, TvMode, false, _movedByHand.Contains(w.Handle)) && MoveWindow(w, Side.Tv, screens, layout))
            {
                _log.Write($"game/emulator window of {w.ExeName} moved itself off the TV: put back");
            }
        }
        WatchHomeWindows();
    }

    private void Forget(nint hwnd)
    {
        _movedAt.Remove(hwnd);
        if (_gameWindowsOnTv.Remove(hwnd, out int gamePid))
        {
            _launchers.GameWindowClosed(hwnd, Now);
            OnGameWindowClosed(gamePid);
        }
        _movedByHand.Remove(hwnd);
        _reported.Remove(hwnd);
        _focusedOnce.Remove(hwnd);
        _placements.ForgetWindow(hwnd);
    }

    /// <summary>Someone activated a window (usually at the desk): tell the game and the console home on the TV they
    /// are still active, so they keep reading the controller.</summary>
    private async void OnForegroundChanged(nint hwnd)
    {
        if (Paused)
        {
            return;
        }
        if (!TvMode || !_settings.Controller.KeepTvGameActive || _preview)
        {
            return;
        }
        try
        {
            await Task.Delay(50, _stop.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        Guarded(() =>
        {
            (ScreenSnapshot screens, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
            int activePid = _windows.Read(hwnd, screens)?.ProcessId ?? 0;
            foreach (WindowInfo w in _rules.KeepActiveTargets(windows, layout, activePid, OverlayOpen(windows), IsHomeMain))
            {
                ActivationMessages.Send(w.Handle);
            }
        });
    }

    // ---------- "move this window" hotkey ----------

    public void MoveActiveWindow()
    {
        ScreenSnapshot screens = ScreenReader.Read();
        ScreenLayout layout = screens.ToLayout(_settings.Tv.ScreenId, _settings.Desk.MainScreenId);
        if (_windows.Read(Foreground.Window, screens) is not WindowInfo w || WindowRules.IsShellWindow(w))
        {
            return;
        }
        if (layout.Tv is null)
        {
            _notify("No TV found", "Windows doesn't see the TV, so nothing was moved.", NotifyKind.Warning);
            return;
        }
        if (w.ExePath.Length == 0)
        {
            _notify("Can't move this window", "It probably runs as administrator.", NotifyKind.Warning);
            return;
        }
        _movedByHand.Add(w.Handle);
        bool toDesk = WindowRules.SideOf(w, layout) == Side.Tv;
        if (!MoveWindow(w, toDesk ? Side.Desk : Side.Tv, screens, layout))
        {
            _notify($"Couldn't move {w.ExeName}", "It's probably in exclusive fullscreen or runs as administrator.", NotifyKind.Warning);
            return;
        }
        SyncSound(force: true);   // your own action: sound follows even with TV mode off
        if (toDesk)
        {
            _notify("Moved to the desk", $"{w.ExeName} is back at your desk, and so is its sound.", NotifyKind.Off);
        }
        else if (_soundOnTv.Contains(w.ExeName))
        {
            _notify("Moved to the TV", $"{w.ExeName} and its sound are on the TV.", NotifyKind.On);
        }
        else
        {
            _notify("Moved to the TV", $"{w.ExeName} has other windows at your desk (or no sound yet), so its sound stays there for now.", NotifyKind.On);
        }
    }

    // ---------- console home ----------

    private int TvScreenIndex() => ScreenReader.Read().IndexOf(_settings.Tv.ScreenId);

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

    /// <summary>"Starting Playnite" (a real start) or "Back to Playnite" (a game on the TV just closed).</summary>
    private void ShowSplash(SplashMode mode)
    {
        if (_home is null || Layout().Tv is not DisplayScreen tv)
        {
            return;
        }
        bool wanted = mode == SplashMode.Start ? _settings.Launcher.LoadingScreenOnStart : _settings.Launcher.LoadingScreenOnReturn;
        if (!wanted)
        {
            return;
        }
        _splash ??= new TvSplashWindow();
        _splashFailed = false;
        _splashMode = mode;
        (string title, string sub) = LoadingScreenText.For(_settings.Launcher, mode == SplashMode.Start, _home.Name);
        TimeSpan expected = TimeSpan.FromSeconds(mode == SplashMode.Start ? 10 : 4);
        _log.Write(_splash.ShowOn(tv.Bounds, title, sub, progress: true, expected)
            ? $"loading screen ({(mode == SplashMode.Start ? "start" : "back from a game")}) on the TV ({tv.Bounds.Width}x{tv.Bounds.Height} at {tv.Bounds.Left},{tv.Bounds.Top})"
            : "loading screen: Windows wouldn't place it exactly on the TV, so it isn't shown");
    }

    private void HideSplash()
    {
        if (_splash is { IsVisible: true })
        {
            _splash.Hide();
            _log.Write($"loading screen hidden after {(DateTime.UtcNow - _splash.ShownAt).TotalSeconds:F1} s");
        }
    }

    private void CheckSplash(ScreenLayout layout, IReadOnlyList<WindowInfo> windows)
    {
        if (_splash is not { IsVisible: true } || _home is null)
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
                HideSplash();
            }
            return;
        }
        if (windows.Any(w => _home.IsMainWindow(w) && w.IsVisible && !w.IsMinimized && layout.IsTv(w.ScreenId)))
        {
            HideSplash();
            return;
        }
        if (!_splashFailed && DateTime.UtcNow - _splash.ShownAt > SplashTimeout && layout.Tv is DisplayScreen tv)
        {
            _splashFailed = true;
            _log.Write($"{_home.Name} didn't appear on the TV within 60 s");
            _splash.ShowOn(tv.Bounds, $"{_home.Name} didn't start", "Press the Xbox button to try again", progress: false);
            _ = HideSplashLaterAsync();
        }
    }

    private async Task HideSplashLaterAsync()
    {
        try
        {
            await Task.Delay(5000, _stop.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        HideSplash();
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