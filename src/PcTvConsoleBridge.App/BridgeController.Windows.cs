using System.Diagnostics;
using System.Windows.Threading;
using PcTvConsoleBridge.App.Ui;
using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Placement;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Windows;
using PcTvConsoleBridge.Platform.Processes;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Windows;

namespace PcTvConsoleBridge.App;

/// <summary>Windows and the console home: games to the TV, everything back when TV mode ends, the console home's own
/// windows, keeping the TV game active, and the "move this window" hotkey.</summary>
internal sealed partial class BridgeController
{
    private static readonly TimeSpan SplashTimeout = TimeSpan.FromSeconds(30);
    private static readonly int[] NewWindowChecksMs = [300, 2000, 5000];   // programs reposition themselves while starting

    private static readonly TimeSpan SlowTick = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan SlowRead = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan SnapshotFresh = TimeSpan.FromMilliseconds(200);

    private readonly HashSet<nint> _movedByHand = [];
    private readonly HashSet<nint> _reported = [];
    private readonly HashSet<nint> _focusedOnce = [];
    private readonly HashSet<nint> _pendingNew = [];
    private readonly HashSet<nint> _cantMove = [];
    private readonly HashSet<string> _adminReported = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Watcher> _watchers = [];
    private WindowEvents? _events;

    /// <summary>A regular check: how often in TV mode and outside it, and whether it is running right now.</summary>
    private sealed class Watcher(DispatcherTimer timer, TimeSpan active, TimeSpan idle)
    {
        public DispatcherTimer Timer { get; } = timer;
        public TimeSpan Active { get; } = active;
        public TimeSpan Idle { get; } = idle;
        public bool Busy { get; set; }
    }

    private void StartWindowWatchers()
    {
        // Window events do most of the work; these regular checks are the safety net. Each runs only while it has
        // something to do, reads the windows off the UI thread first (one reading shared by the checks of the same
        // moment), and runs less often while TV mode is off.
        Every("games to the TV", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), () => TvMode, () => true, PullGamesToTv);
        Every("console home windows", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), () => TvMode && _home is not null, () => true, WatchHomeWindows);
        Every("loading screen", TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(1), () => _splash is { IsVisible: true }, () => true, () =>
        {
            (_, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
            CheckSplash(layout, windows);   // ends it the moment the home appears
        });
        Every("console home", TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), () => _home is not null, () => TvMode || _closeHomeAfterGame, WatchHome);
        Every("sound follows windows", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3),
            () => _audio is not null && _settings.Sound.FollowWindows && (TvMode || _soundOnTv.Count > 0), () => true, () => SyncSound(force: false));
        // With TV mode off only the moves just made are checked: programs that keep the TV setting may stay listed for weeks.
        EveryAsync("sound check", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2),
            () => _audio is not null && (_soundChecks.Count > 0 || (TvMode && _soundOnTv.Count > 0)), CheckSoundMovesAsync);
        EveryAsync("TV as main display for a game", TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2),
            () => (TvMode && _settings.Games.TvMainExes.Count > 0) || _display.TvMainForGame, WatchTvMainGames);
        StartQuestions();
        StartDisconnectWatch();
        StartTvMainWatch();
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
        foreach (Watcher w in _watchers)
        {
            w.Timer.Stop();
        }
        _events?.Dispose();
    }

    /// <summary>TV mode changed: the checks switch to their TV-mode or resting pace.</summary>
    private void UpdateWatcherPace()
    {
        foreach (Watcher w in _watchers)
        {
            TimeSpan interval = TvMode ? w.Active : w.Idle;
            if (w.Timer.Interval != interval)
            {
                w.Timer.Interval = interval;
            }
        }
    }

    /// <param name="wanted">Asked first on each tick: the check only runs when there is something to do.</param>
    /// <param name="needsWindows">The check reads the windows: they are read off the UI thread before it runs.</param>
    private void Every(string name, TimeSpan active, TimeSpan idle, Func<bool> wanted, Func<bool> needsWindows, Action tick) =>
        EveryAsync(name, active, idle, wanted, async () =>
        {
            if (needsWindows())
            {
                await RefreshSnapAsync();
                if (Paused || !wanted())
                {
                    return;   // changed while the windows were read
                }
            }
            long start = Stopwatch.GetTimestamp();
            Guarded(tick, name);
            TimeSpan took = Stopwatch.GetElapsedTime(start);
            if (took > SlowTick)
            {
                LogThrottled("slow:" + name, $"slow check: {name} took {took.TotalMilliseconds:F0} ms on the UI thread");
            }
        });

    private void EveryAsync(string name, TimeSpan active, TimeSpan idle, Func<bool> wanted, Func<Task> tick)
    {
        var t = new DispatcherTimer(DispatcherPriority.Background, _ui) { Interval = TvMode ? active : idle };
        var watcher = new Watcher(t, active, idle);
        t.Tick += async (_, _) =>
        {
            if (Paused || watcher.Busy || !wanted())
            {
                return;
            }
            watcher.Busy = true;   // a slow tick is never overlapped by the next one
            try
            {
                await tick();
            }
#pragma warning disable CA1031 // watchers must survive anything
            catch (Exception e)
#pragma warning restore CA1031
            {
                LogThrottled("error:" + name, $"ERROR in {name} (kept running): {e.Message}");
            }
            finally
            {
                watcher.Busy = false;
            }
        };
        t.Start();
        _watchers.Add(watcher);
    }

    /// <summary>A failing check is logged (at most once a minute per kind) and the watchers keep running.</summary>
    private void Guarded(Action action, string? name = null)
    {
        try
        {
            action();
        }
#pragma warning disable CA1031 // watchers must survive anything (windows close mid-check, etc.)
        catch (Exception e)
#pragma warning restore CA1031
        {
            string what = name ?? action.Method.Name;
            LogThrottled("error:" + what, $"ERROR in {what} (kept running): {e.Message}");
        }
    }

    private void LogThrottled(string key, string message)
    {
        if (!_wouldLogged.TryGetValue(key, out DateTime at) || DateTime.UtcNow - at > TimeSpan.FromMinutes(1))
        {
            _wouldLogged[key] = DateTime.UtcNow;
            _log.Write(message);
        }
    }

    // ---------- reading the windows ----------

    private sealed record Snapshot(ScreenSnapshot Screens, ScreenLayout Layout, IReadOnlyList<WindowInfo> Windows);

    private Snapshot? _snap;
    private long _snapAt;
    private int _snapVersion;

    /// <summary>Screens and every window except the app's own (its toasts and loading screen are never moved). A reading
    /// from the last 200 ms is reused (the checks of one moment share it); a move or a window event makes it stale.</summary>
    private (ScreenSnapshot Screens, ScreenLayout Layout, IReadOnlyList<WindowInfo> Windows) Snap()
    {
        if (_snap is null || Stopwatch.GetElapsedTime(_snapAt) > SnapshotFresh)
        {
            _snap = ReadSnapshot(_settings.Tv.ScreenId, DeskMainId);
            _snapAt = Stopwatch.GetTimestamp();
        }
        return (_snap.Screens, _snap.Layout, _snap.Windows);
    }

    /// <summary>Reads the windows on a worker thread, so the UI thread (Settings, notifications) never waits for it.
    /// Safe: reading titles uses InternalGetWindowText, which never sends a message to another window.</summary>
    private async Task RefreshSnapAsync()
    {
        if (_snap is not null && Stopwatch.GetElapsedTime(_snapAt) <= SnapshotFresh)
        {
            return;
        }
        int version = _snapVersion;
        string tvId = _settings.Tv.ScreenId;
        string? deskMain = DeskMainId;
        long start = Stopwatch.GetTimestamp();
        Snapshot fresh = await Task.Run(() => ReadSnapshot(tvId, deskMain));
        TimeSpan took = Stopwatch.GetElapsedTime(start);
        if (took > SlowRead)
        {
            LogThrottled("slow:read", $"slow check: reading the windows took {took.TotalMilliseconds:F0} ms");
        }
        if (version == _snapVersion)   // nothing moved meanwhile
        {
            _snap = fresh;
            _snapAt = Stopwatch.GetTimestamp();
        }
    }

    private Snapshot ReadSnapshot(string tvId, string? deskMain)
    {
        ScreenSnapshot screens = ScreenReader.Read();
        ScreenLayout layout = screens.ToLayout(tvId, deskMain);
        int me = Environment.ProcessId;
        return new Snapshot(screens, layout, [.. _windows.ReadAll(screens).Where(w => w.ProcessId != me)]);
    }

    /// <summary>Windows changed (moved, opened, closed, TV mode, screens): the next check reads them again.</summary>
    private void InvalidateSnap()
    {
        _snap = null;
        _snapVersion++;
    }

    private bool IsHomeMain(WindowInfo w) => _home?.IsMainWindow(w) ?? false;

    private bool OverlayOpen(IReadOnlyList<WindowInfo> windows) => _home is not null && windows.Any(_home.IsOverlay);

    // ---------- moving ----------

    /// <summary>To its remembered spot on that side, else centred/filled on the TV or main desk screen.</summary>
    private bool MoveWindow(WindowInfo w, Side side, ScreenSnapshot screens, ScreenLayout layout)
    {
        if (_cantMove.Contains(w.Handle))
        {
            return false;   // runs as administrator: Windows won't let the app move it, so it isn't tried again
        }
        MoveResult r = MovePlanner.Plan(w, side, layout, _placements);
        if (r.Plan is MovePlan.CannotMove)
        {
            return false;
        }
        bool done = false;
        Act($"move {w.ExeName} to the {(side == Side.Tv ? "TV" : "desk")}", () => done = WindowMover.Apply(w, r.Plan, screens));
        InvalidateSnap();
        if (!done && !_preview && RunsAsAdmin(w))
        {
            _cantMove.Add(w.Handle);
        }
        return done || _preview;
    }

    /// <summary>
    /// The window's program runs as administrator and the app doesn't: Windows doesn't let a normal program move an
    /// administrator's windows (UIPI). Logged and told once per program, with what to do about it.
    /// </summary>
    private bool RunsAsAdmin(WindowInfo w)
    {
        if (ProcessElevation.ThisIsElevated || ProcessElevation.IsElevated(w.ProcessId) != true)
        {
            return false;
        }
        string exe = w.ExeName.Length > 0 ? w.ExeName : "A program";
        if (_adminReported.Add(exe))
        {
            _log.Write($"{exe} runs as administrator: Windows doesn't let the app move its windows");
            _notify($"{exe} runs as administrator",
                "Windows doesn't let PlayBridge move its windows, so it can't follow the TV. Start it without \u201cRun as " +
                "administrator\u201d (check its shortcut and its Compatibility settings).", NotifyKind.Warning);
        }
        return true;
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
        if (!TvMode || !_screensReady.IsCompleted)
        {
            return;   // while the screens are being rearranged "the TV" isn't where it will be
        }
        (ScreenSnapshot screens, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
        if (layout.Tv is null || OverlayOpen(windows))
        {
            return;
        }
        foreach (WindowInfo w in windows)
        {
            bool onTv = layout.IsTv(w.ScreenId);
            if (_rules.ShouldPullToTv(w, layout, TvMode, false, StaysWhereItIs(w.Handle)) && PutOnTv(w, screens, layout))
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
                if (_gameWindowsOnTv.TryAdd(w.Handle, w.ProcessId))
                {
                    SuggestLauncher(w);
                }
                _launchers.Seen(w);
            }
        }
        CloseFinishedLaunchers(windows);
    }

    private readonly PutBackLimit _putBacks = new();

    /// <summary>Moved by hand, or a game that keeps putting its window elsewhere: the app doesn't move it.</summary>
    private bool StaysWhereItIs(nint hwnd) => _movedByHand.Contains(hwnd) || _putBacks.IsLeftAlone(hwnd);

    /// <summary>A game window to the TV, unless it came off the TV again and again: then it is left alone (moving it
    /// every few seconds makes the screens flicker and can leave the game black).</summary>
    private bool PutOnTv(WindowInfo w, ScreenSnapshot screens, ScreenLayout layout)
    {
        if (_cantMove.Contains(w.Handle))
        {
            return false;   // an administrator's window: it never moved, so it doesn't "keep moving back" either
        }
        switch (_putBacks.Next(w.Handle, Now))
        {
            case PutBack.Move:
                return MoveWindow(w, Side.Tv, screens, layout);
            case PutBack.GiveUpNow:
                _log.Write($"{w.ExeName} moved its window off the TV {PutBackLimit.MaxMoves} times within " +
                           $"{PutBackLimit.Window.TotalSeconds:F0} s: left where it puts it");
                _notify($"{w.ExeName} won't stay on the TV",
                    "It keeps moving its window back, so PlayBridge leaves it there. Choose the TV in the game's own " +
                    "display settings, or mark it “TV as main display” in Settings → Games.", NotifyKind.Warning);
                return false;
            default:
                return false;
        }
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
        InvalidateSnap();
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
            case NewWindowAction.MoveToTv when !_putBacks.IsLeftAlone(hwnd):
                PutOnTv(w, screens, layout);
                SyncSound(force: false);
                break;
            case NewWindowAction.FitToScreen when !_cantMove.Contains(hwnd) && MovePlanner.FitToScreen(w, layout) is MovePlan.Center fit:
                _log.Write($"a window of {w.ExeName} opened bigger than its screen ({w.Bounds.Width}x{w.Bounds.Height}): fitted into it");
                Act($"fit {w.ExeName} into its screen", () => WindowMover.Apply(w, fit, screens));
                InvalidateSnap();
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
        InvalidateSnap();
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
            if (_rules.ShouldPullToTv(w, layout, TvMode, false, StaysWhereItIs(w.Handle)) && PutOnTv(w, screens, layout))
            {
                _log.Write($"game/emulator window of {w.ExeName} moved itself off the TV: put back");
            }
        }
        WatchHomeWindows();
    }

    private void Forget(nint hwnd)
    {
        InvalidateSnap();
        _cantMove.Remove(hwnd);
        _putBacks.Forget(hwnd);
        _movedAt.Remove(hwnd);
        if (_gameWindowsOnTv.Remove(hwnd, out int gamePid))
        {
            if (_launchers.GameWindowClosed(hwnd, Now))
            {
                OnGameWindowClosed(gamePid);
            }
            else
            {
                // A game's own launcher closed: that is usually its game starting, not the way back to the home.
                _log.Write("a game's launcher closed: its game is starting, no \"back to\" loading screen");
            }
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
        if (!TvMode || !_settings.Controller.KeepTvGameActive || _preview || QuestionOnTv)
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
            if (QuestionOnTv)
            {
                return;   // answered with the controller: the console home must not read it too
            }
            (ScreenSnapshot screens, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
            int activePid = _windows.Read(hwnd, screens)?.ProcessId ?? 0;
            foreach (WindowInfo w in _rules.KeepActiveTargets(windows, layout, activePid, OverlayOpen(windows), IsHomeMain))
            {
                ActivationMessages.Send(w.Handle);
            }
        });
    }

    // ---------- the TV as main display while some games run ----------

    /// <summary>
    /// Every 0.5 s in TV mode when games are listed under "TV as main display": when one starts, the TV becomes
    /// Windows' main display (the game opens there), and when the last one ends, the user's layout comes back. Polled,
    /// because a normal program can't be told when processes start; the process list is read off the UI thread.
    /// </summary>
    private async Task WatchTvMainGames()
    {
        IReadOnlyList<string> listed = _settings.Games.TvMainExes;
        IReadOnlySet<string> running = listed.Count == 0 ? new HashSet<string>() : await Task.Run(SafeProcess.RunningExeNames);
        string? game = TvMode ? listed.FirstOrDefault(running.Contains) : null;
        if (game is not null && !_display.TvMainForGame && Layout().Tv is not null)
        {
            if (_display.ApplyForGame(game))
            {
                _deskBounds = null;
                InvalidateSnap();
                _screensReady = WaitForScreensAsync(tvMustBeMain: true);   // nothing is moved until the TV is in its new place
            }
        }
        else if (game is null && _display.TvMainForGame && _display.RestoreAfterGame())
        {
            _deskBounds = null;
            InvalidateSnap();   // programs that started at the TV's scaling are asked about at TV mode off
            if (TvMode)
            {
                _screensReady = WaitForScreensAsync(tvMustBeMain: false);
            }
        }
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
        if (_cantMove.Contains(w.Handle) || (!ProcessElevation.ThisIsElevated && ProcessElevation.IsElevated(w.ProcessId) == true))
        {
            _adminReported.Remove(w.ExeName);   // asked by hand: always say why
            RunsAsAdmin(w);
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
