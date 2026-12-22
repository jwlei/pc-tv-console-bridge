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
    private bool _splashFailed;

    // ---------- console home ----------

    /// <summary>Where the TV is right now (its place in Windows' screen list, and whether it is the main display).</summary>
    private TvScreenSpot TvSpot()
    {
        ScreenSnapshot screens = ScreenReader.Read();
        return new TvScreenSpot(screens.IndexOf(_settings.Tv.ScreenId),
            string.Equals(screens.Primary?.Screen.HardwareId, _settings.Tv.ScreenId, StringComparison.OrdinalIgnoreCase));
    }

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

    /// <summary>Opening, closing and restarting the console home, one after the other.</summary>
    private readonly HomeTurns _homeTurns;

    private Task HomeTurn(HomeWish wish, Func<Task> work)
    {
        if (_homeTurns.Busy && _homeTurns.Wanted != wish)
        {
            _log.Write($"{_home?.Name} is busy: after that it {(wish == HomeWish.OnTv ? "opens on the TV" : "goes to the background")}");
        }
        return _homeTurns.RunAsync(wish, work);
    }

    /// <summary>Start / switch / bring to the front. A real start shows the loading screen on the TV.</summary>
    private Task OpenHomeAsync()
    {
        if (_home is not { } home)
        {
            return Task.CompletedTask;
        }
        if (_preview)
        {
            Act($"open {home.Name} on the TV", () => { });
            return Task.CompletedTask;
        }
        _closeHomeAfterGame = false;   // wanted on the TV after all
        bool forTvMode = TvMode;
        return HomeTurn(HomeWish.OnTv, async () =>
        {
            await _screensReady;   // TV mode just made the TV the main display: start on the TV, not where it was
            if (forTvMode && !TvMode)
            {
                return;   // the TV left meanwhile
            }
            bool starting = await home.OpenAsync(TvSpot(), _stop.Token);
            if (starting && TvMode)
            {
                ShowSplash(SplashMode.Start);
            }
        });
    }

    /// <summary>TV left the PC: the console home goes back to the tray. A running game keeps it open (closing it would
    /// stop the game's playtime count): <see cref="_closeHomeAfterGame"/> then sends it there when the game ends.</summary>
    private Task CloseHomeToBackgroundAsync()
    {
        if (_home is not { } home || (!_homeTurns.Busy && !home.IsRunning()))
        {
            return Task.CompletedTask;   // busy: it may be about to open
        }
        return SendHomeToBackground(home, "TV left the PC");
    }

    private Task SendHomeToBackground(IConsoleHome home, string why)
    {
        if (_preview)
        {
            Act($"send {home.Name} to the background", () => { });
            return Task.CompletedTask;
        }
        return HomeTurn(HomeWish.InBackground, async () =>
        {
            if (!home.IsRunning())
            {
                return;
            }
            if (_rules.IsGameRunning(Snap().Windows))
            {
                _closeHomeAfterGame = true;
                _log.Write($"{home.Name} left open while a game runs: to the tray when it ends");
                return;
            }
            _log.Write($"{why}: sending {home.Name} to the background");
            await home.CloseToBackgroundAsync(() => _homeTurns.Wanted == HomeWish.InBackground, _stop.Token);
        });
    }

    /// <summary>The console home was left open for a game while it should go to the tray (the TV left the PC). When
    /// the game ends it would come back to the front, on a TV nobody is watching, and take the focus from the desk.</summary>
    private bool _closeHomeAfterGame;

    /// <summary>The game it was left open for has ended: now it goes to the tray.</summary>
    private void CloseHomeIfGameEnded(IReadOnlyList<WindowInfo> windows)
    {
        if (!_closeHomeAfterGame || _home is null || _homeTurns.Busy || _rules.IsGameRunning(windows))
        {
            return;
        }
        _closeHomeAfterGame = false;
        if (TvMode || !_home.IsRunning())
        {
            return;   // back in TV mode (wanted on the TV), or already closed
        }
        _ = SendHomeToBackground(_home, "the game ended");
    }

    /// <summary>Every 2 s: keep the console home on the TV (moved there; Playnite: restarted, at most once a minute —
    /// its menus follow its own screen setting), and prepare its next start a few seconds after it closed. Never
    /// while a game runs: moving a window can bring it in front of the game, and closing Playnite stops the game's
    /// playtime count. Once the game has ended, the next check does it.</summary>
    private void WatchHome()
    {
        if (_home is null || !_screensReady.IsCompleted)
        {
            return;   // while the screens are being rearranged, "on another screen" may be the TV's old place
        }
        bool running = _home.IsRunning();
        if (running && !TvMode && _closeHomeAfterGame)
        {
            CloseHomeIfGameEnded(Snap().Windows);
        }
        if (running && TvMode && !_homeTurns.Busy && (_lastHomeRestart is null || Now - _lastHomeRestart.Value > TimeSpan.FromMinutes(1)))
        {
            (ScreenSnapshot screens, ScreenLayout layout, IReadOnlyList<WindowInfo> windows) = Snap();
            WindowInfo? off = _home.MainWindowOffTv([.. windows.Where(w => !_movedByHand.Contains(w.Handle))], layout);
            if (off is not null && _rules.IsGameRunning(windows))
            {
                LogThrottled("home-off-tv-game", $"{_home.Name} is on another screen ({off.ScreenId}): moved to the TV when the game ends");
            }
            else if (off is not null && !_home.MovesByRestart)
            {
                MoveHomeToTv(_home, off, screens, layout);
            }
            else if (off is not null)
            {
                RestartHomeOnTv(off);
            }
        }
        if (!running && _homeWasRunning && !_preview)
        {
            _ = PrepareNextStartAsync();
        }
        _homeWasRunning = running;
    }

    private void MoveHomeToTv(IConsoleHome home, WindowInfo off, ScreenSnapshot screens, ScreenLayout layout)
    {
        if (_cantMove.Contains(off.Handle))
        {
            return;
        }
        switch (_putBacks.Next(off.Handle, Now))
        {
            case PutBack.Move when MoveWindow(off, Side.Tv, screens, layout):
                _log.Write($"{home.Name} opened on another screen ({off.ScreenId}): moved to the TV");
                break;
            case PutBack.GiveUpNow:
                _log.Write($"{home.Name} left the TV {PutBackLimit.MaxMoves} times within {PutBackLimit.Window.TotalSeconds:F0} s: left where it puts itself");
                _notify($"{home.Name} won't stay on the TV",
                    "It keeps moving its window back, so PlayBridge leaves it there. Choose the TV in its own display settings.", NotifyKind.Warning);
                break;
        }
    }

    /// <summary>Playnite opened on another screen: closed and started again on the TV, behind the loading screen (else
    /// the TV shows it closing and the bare desktop for a quarter of a minute).</summary>
    private void RestartHomeOnTv(WindowInfo off)
    {
        IConsoleHome home = _home!;
        _lastHomeRestart = Now;
        _log.Write($"{home.Name} opened on another screen ({off.ScreenId}): restarting it on the TV");
        _notify($"Moving {home.Name} to the TV", $"Restarting {home.Name} so its menus show on the TV too.", NotifyKind.Info);
        if (!Act($"restart {home.Name} on the TV", () => { }))
        {
            return;
        }
        ShowSplash(SplashMode.Start, restart: true);
        _ = HomeTurn(HomeWish.OnTv, async () =>
        {
            if (!await home.RestartAsync(TvSpot, () => _homeTurns.Wanted == HomeWish.OnTv, _stop.Token))
            {
                FadeOutSplash();
                _notify($"Couldn't restart {home.Name}", $"Close {home.Name} yourself; it will open on the TV next time.", NotifyKind.Warning);
            }
        });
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
        Guarded(() => _home?.AfterStopped(TvSpot()));
    }

    /// <summary>Every 250 ms in TV mode: the console home's other windows (overlay, menus, game splash screens) go to
    /// the TV, each gets focus once (only the overlay while it is open), and the loading screen ends when the home
    /// appears.</summary>
    private void WatchHomeWindows()
    {
        if (_home is null || !TvMode || !_screensReady.IsCompleted)
        {
            return;   // while the screens are being rearranged "the TV" isn't where it will be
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
        if (!gameOnTv && overlay is null)
        {
            KeepHomeFillingTv(windows, layout, layout.Tv.Bounds);
        }
        nint front = Foreground.Window;
        bool gameInFront = _windows.Read(front, screens) is WindowInfo f && f.IsMainWindow && _rules.Games.IsGame(f.ExePath);
        foreach (WindowInfo w in _home.SatelliteWindows(windows, layout, gameOnTv))
        {
            if (SatellitePlacement.Target(w, layout) is ScreenRect target &&
                Act($"move {_home.Name}'s window of {w.ExeName} to the TV", () => WindowMover.SetBounds(w.Handle, target)))
            {
                _log.Write($"{_home.Name} window of {w.ExeName} opened on another screen: moved to the TV");
            }
            // Each window once, and never over a game that has the keyboard (only the overlay is meant to do that).
            if (!_focusedOnce.Contains(w.Handle)
                && SatelliteFocus.Wanted(overlay?.Handle == w.Handle, overlay is not null, front == w.Handle, gameInFront))
            {
                _focusedOnce.Add(w.Handle);
                Act($"focus {_home.Name}'s window of {w.ExeName}", () => WindowCommands.Activate(w.Handle));
            }
            else if (front == w.Handle || overlay is not null)
            {
                _focusedOnce.Add(w.Handle);   // it has the focus already, or the overlay keeps it
            }
        }
    }

    private readonly HomeFill _homeFill = new();

    /// <summary>The console home opened half across two screens or in the wrong size: put back to fill the TV (a few
    /// times at most, see <see cref="PutBackLimit"/>). The log keeps where it was.</summary>
    private void KeepHomeFillingTv(IReadOnlyList<WindowInfo> windows, ScreenLayout layout, ScreenRect tv)
    {
        if (_home is not { AlwaysFullScreen: true } home)
        {
            return;
        }
        WindowInfo? main = windows.FirstOrDefault(w => w.IsMainWindow && home.IsMainWindow(w) && !w.IsMinimized);
        if (!_homeFill.ShouldFill(main, layout, Now) || StaysWhereItIs(main!.Handle))
        {
            return;
        }
        string was = $"{main.Bounds.Width}x{main.Bounds.Height} at {main.Bounds.Left},{main.Bounds.Top}";
        if (_putBacks.Next(main.Handle, Now) != PutBack.Move)
        {
            _log.Write($"{home.Name} doesn't keep filling the TV ({was}): left as it is");
            return;
        }
        bool moved = false;
        if (Act($"make {home.Name} fill the TV", () => moved = WindowMover.SetBounds(main.Handle, tv)))
        {
            _log.Write($"{home.Name} didn't fill the TV ({was}): " +
                       (moved ? $"put back to {tv.Width}x{tv.Height} at {tv.Left},{tv.Top}" : "Windows refused to move it"));
        }
        InvalidateSnap();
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

    /// <summary>The loading screen covers a restart (Playnite on the wrong screen): it takes longer than a start, so
    /// it isn't learned from and gets more time.</summary>
    private bool _splashIsRestart;

    /// <summary>Closing Playnite before a restart took about 14 s in the owner's log: added to the estimate.</summary>
    private static readonly TimeSpan RestartCloseTime = TimeSpan.FromSeconds(12);

    /// <summary>"Starting Playnite" (a real start or a restart) or "Back to Playnite" (a game on the TV just closed).</summary>
    private void ShowSplash(SplashMode mode, bool restart = false)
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
        _splashIsRestart = restart;
        (string title, string sub) = LoadingScreenText.For(_settings.Launcher, mode == SplashMode.Start, _home.Name);
        AppState state = _stateStore.Load().Value;
        TimeSpan expected = LoadingEta.Expected(mode == SplashMode.Start ? state.HomeStartSeconds : state.HomeReturnSeconds, mode == SplashMode.Start)
                            + (restart ? RestartCloseTime : TimeSpan.Zero);
        bool shown = _splash.ShowOn(tv.Bounds, title, sub, progress: true, expected);
        _splashUp = shown;
        string kind = restart ? "restart" : mode == SplashMode.Start ? "start" : "back from a game";
        _log.Write(shown
            ? $"loading screen ({kind}, expected {expected.TotalSeconds:F1} s) on the TV ({tv.Bounds.Width}x{tv.Bounds.Height} at {tv.Bounds.Left},{tv.Bounds.Top})"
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
        Remember(s => mode == SplashMode.Start
            ? s with { HomeStartSeconds = LoadingEta.Add(s.HomeStartSeconds, took) }
            : s with { HomeReturnSeconds = LoadingEta.Add(s.HomeReturnSeconds, took) });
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
        if (windows.FirstOrDefault(w => _home.IsMainWindow(w) && w.IsVisible && !w.IsMinimized && layout.IsTv(w.ScreenId)) is WindowInfo main)
        {
            _log.Write($"{_home.Name}'s window appeared: {main.Bounds.Width}x{main.Bounds.Height} at {main.Bounds.Left},{main.Bounds.Top}");
            FadeOutSplash(learn: !_splashIsRestart);
            return;
        }
        TimeSpan limit = SplashTimeout + (_splashIsRestart ? RestartCloseTime : TimeSpan.Zero);
        if (!_splashFailed && DateTime.UtcNow - _splash.ShownAt > limit && layout.Tv is DisplayScreen tv)
        {
            _splashFailed = true;
            string? why = _home.StartProblem();
            _log.Write($"{_home.Name} didn't appear on the TV within {limit.TotalSeconds:F0} s" + (why is null ? "" : ": " + why));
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
    private readonly LauncherGuess _launcherGuess = new();
    private readonly HashSet<string> _launcherAsked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A game window showed up on the TV (each window once). When another program of the same game opened one
    /// shortly before, that is probably the game's own launcher: asks (after the game) whether to mark it as one.</summary>
    private void SuggestLauncher(WindowInfo game)
    {
        if (_home is null || _preview || game.ExePath.Length == 0 || _launchers.IsLauncher(game.ExeName)
            || _launcherGuess.GameWindowOpened(_rules.Games, game.ExePath, Now) is not string launcherPath)
        {
            return;
        }
        string launcher = WindowInfo.ExeNameOf(launcherPath);
        if (_launchers.IsLauncher(launcher) || _settings.Games.IgnoredExes.Contains(launcher, StringComparer.OrdinalIgnoreCase)
            || _stateStore.Load().Value.LauncherSuggestionsDeclined.Contains(launcher, StringComparer.OrdinalIgnoreCase)
            || !_launcherAsked.Add(launcher))
        {
            return;
        }
        _log.Write($"{launcher} opened {game.ExeName}: asking whether it is a game launcher (after the game)");
        string home = _home.Name;
        Ask(new UserQuestion("launcher|" + launcher, $"is {launcher} a game launcher", $"Is {launcher} a game launcher?",
            $"It started {game.ExeName} just before. If it is that game's own launcher, PlayBridge closes it when the " +
            $"game ends, so you are back in {home} instead of the launcher.",
            [
                ("No", () =>
                {
                    Remember(s => s with { LauncherSuggestionsDeclined = [.. s.LauncherSuggestionsDeclined.Append(launcher).Distinct(StringComparer.OrdinalIgnoreCase)] });
                    _log.Write($"{launcher}: not a game launcher (won't ask again)");
                }),
                ("Yes, it's a launcher", () =>
                {
                    ChangeSetting(s => s with { Games = s.Games with { LauncherExes = [.. s.Games.LauncherExes.Append(launcher).Distinct(StringComparer.OrdinalIgnoreCase)] } });
                    _log.Write($"{launcher}: marked as a game launcher");
                    _notify("Game launcher marked", $"{launcher} now closes when its game ends. Settings → Games changes it.", NotifyKind.Info);
                }),
            ],
            NoAnswer: () => _launcherAsked.Remove(launcher)));   // asked again the next time
    }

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
            if (!TvMode && _closeHomeAfterGame)
            {
                CloseHomeIfGameEnded(Snap().Windows);   // the TV left during the game: the home goes to the tray now
                return;
            }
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
