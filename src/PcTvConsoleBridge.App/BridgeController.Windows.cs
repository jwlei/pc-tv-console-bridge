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
    private WindowEvents? _events;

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
                _fullResolution.Check(w, screens);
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
        ScreenLayout layout = screens.ToLayout(_settings.Tv.ScreenId, DeskMainId);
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
        ScreenLayout layout = screens.ToLayout(_settings.Tv.ScreenId, DeskMainId);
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
}
