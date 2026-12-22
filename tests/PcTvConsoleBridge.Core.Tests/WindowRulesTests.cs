using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Placement;
using PcTvConsoleBridge.Core.Windows;
using static PcTvConsoleBridge.Core.Tests.TestScreens;

namespace PcTvConsoleBridge.Core.Tests;

public class WindowRulesTests
{
    private readonly WindowRules _rules = new(new GameCatalog([GamesRoot]));
    private readonly ScreenLayout _layout = Layout();
    private static bool NotHome(WindowInfo _) => false;

    [Fact]
    public void Side_of_a_window_follows_its_screen()
    {
        Assert.Equal(Side.Desk, WindowRules.SideOf(GameOnDesk(), _layout));
        Assert.Equal(Side.Tv, WindowRules.SideOf(GameOnTv(), _layout));
    }

    [Fact]
    public void Minimised_window_counts_where_it_will_restore_to()
    {
        WindowInfo w = GameOnDesk() with
        {
            IsMinimized = true,
            ScreenId = DeskId,                                       // Windows parks it somewhere
            RestoreBounds = ScreenRect.FromSize(3000, 200, 1280, 720), // but it restores on the TV
        };
        Assert.Equal(Side.Tv, WindowRules.SideOf(w, _layout));
    }

    [Fact]
    public void Without_a_tv_everything_is_desk()
    {
        Assert.Equal(Side.Desk, WindowRules.SideOf(GameOnTv(), Layout(tvConnected: false)));
    }

    [Fact]
    public void New_game_window_goes_to_the_tv_in_tv_mode()
    {
        Assert.Equal(NewWindowAction.MoveToTv, _rules.DecideNewWindow(GameOnDesk(), _layout, tvModeOn: true, overlayOpen: false, movedByHand: false));
    }

    [Fact]
    public void New_non_game_window_stays_at_the_desk_in_tv_mode()
    {
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(AppOnDesk(), _layout, true, false, false));
    }

    [Fact]
    public void New_game_window_is_left_alone_while_the_overlay_is_open_or_moved_by_hand()
    {
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(GameOnDesk(), _layout, true, overlayOpen: true, movedByHand: false));
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(GameOnDesk(), _layout, true, false, movedByHand: true));
    }

    [Fact]
    public void Tv_mode_off_any_new_window_on_the_tv_goes_to_the_desk()
    {
        Assert.Equal(NewWindowAction.MoveToDesk, _rules.DecideNewWindow(AppOnTv(), _layout, tvModeOn: false, false, false));
        Assert.Equal(NewWindowAction.MoveToDesk, _rules.DecideNewWindow(GameOnTv(), _layout, tvModeOn: false, false, false));
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(GameOnDesk(), _layout, tvModeOn: false, false, false));
    }

    [Fact]
    public void Program_saved_at_tv_size_is_fitted_into_its_desk_screen()
    {
        // Closed while it was on the 300 % TV: reopens three times too big, over the desk and the side screen.
        WindowInfo tooBig = AppOnDesk() with { Bounds = ScreenRect.FromSize(-600, 0, 3000, 1300) };
        Assert.Equal(NewWindowAction.FitToScreen, _rules.DecideNewWindow(tooBig, _layout, tvModeOn: false, false, false));
        Assert.Equal(NewWindowAction.FitToScreen, _rules.DecideNewWindow(tooBig, _layout, tvModeOn: true, false, false));

        MovePlan.Center? fit = MovePlanner.FitToScreen(tooBig, _layout);
        // Only the width is too big: it becomes the desk screen's width; the height that fits is kept, centred.
        Assert.Equal(new ScreenRect(0, 46, 2560, 1346), fit?.Rect);
    }

    [Fact]
    public void Borderless_full_screen_program_at_the_desk_is_not_resized()
    {
        ScreenRect screen = _layout.ById(AppOnDesk().ScreenId)!.Bounds;
        WindowInfo fullScreen = AppOnDesk() with { Bounds = screen };
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(fullScreen, _layout, tvModeOn: false, false, false));

        // Covering the screen and well beyond it is the TV-sized window, not full screen.
        WindowInfo tvSize = AppOnDesk() with { Bounds = ScreenRect.FromSize(screen.Left - 10, screen.Top, screen.Width * 2, screen.Height) };
        Assert.Equal(NewWindowAction.FitToScreen, _rules.DecideNewWindow(tvSize, _layout, tvModeOn: false, false, false));
    }

    [Fact]
    public void Windows_that_fit_their_screen_or_are_maximised_or_games_are_not_resized()
    {
        // Snapped to fill the screen: the invisible borders make it a little bigger than the work area.
        WindowInfo filling = AppOnDesk() with { Bounds = ScreenRect.FromSize(-8, 0, 2576, 1400) };
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(filling, _layout, false, false, false));

        WindowInfo maximised = AppOnDesk() with { Bounds = ScreenRect.FromSize(-600, 0, 3000, 1300), IsMaximized = true };
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(maximised, _layout, false, false, false));

        WindowInfo bigGame = GameOnDesk() with { Bounds = ScreenRect.FromSize(-600, 0, 3000, 1300) };
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(bigGame, _layout, false, false, false));
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(bigGame, _layout, true, overlayOpen: true, movedByHand: false));
    }

    [Fact]
    public void Dialogs_tool_windows_and_the_shell_are_never_moved()
    {
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(GameOnDesk() with { HasOwner = true }, _layout, true, false, false));
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(GameOnDesk() with { IsToolWindow = true }, _layout, true, false, false));
        Assert.Equal(NewWindowAction.None, _rules.DecideNewWindow(AppOnTv() with { ClassName = "Shell_SecondaryTrayWnd" }, _layout, false, false, false));
    }

    [Fact]
    public void Sweep_pulls_game_windows_to_the_tv()
    {
        Assert.True(_rules.ShouldPullToTv(GameOnDesk(), _layout, tvModeOn: true, overlayOpen: false, movedByHand: false));
        Assert.False(_rules.ShouldPullToTv(GameOnTv(), _layout, true, false, false));        // already there
        Assert.False(_rules.ShouldPullToTv(GameOnDesk(), _layout, tvModeOn: false, false, false));
        Assert.False(_rules.ShouldPullToTv(GameOnDesk(), _layout, true, overlayOpen: true, false));
        Assert.False(_rules.ShouldPullToTv(GameOnDesk(), _layout, true, false, movedByHand: true));
        Assert.False(_rules.ShouldPullToTv(GameOnDesk(), Layout(tvConnected: false), true, false, false));
        Assert.False(_rules.ShouldPullToTv(AppOnDesk(), _layout, true, false, false));       // not a game
    }

    [Fact]
    public void Sweep_skips_small_minimised_and_tool_windows()
    {
        WindowInfo small = GameOnDesk() with { Bounds = ScreenRect.FromSize(0, 0, 299, 400) };
        Assert.False(_rules.ShouldPullToTv(small, _layout, true, false, false));
        Assert.False(_rules.ShouldPullToTv(GameOnDesk() with { IsMinimized = true }, _layout, true, false, false));
        Assert.False(_rules.ShouldPullToTv(GameOnDesk() with { IsToolWindow = true }, _layout, true, false, false));
    }

    [Fact]
    public void Tv_mode_off_returns_tv_windows_except_the_console_home()
    {
        WindowInfo home = AppOnTv(@"C:\Users\u\AppData\Local\Playnite\Playnite.FullscreenApp.exe", handle: 10);
        WindowInfo minimisedOnTv = AppOnTv(handle: 11) with
        {
            IsMinimized = true,
            ScreenId = DeskId,
        };
        WindowInfo cloaked = AppOnTv(handle: 12) with { IsCloaked = true };
        WindowInfo[] all = [GameOnDesk(), GameOnTv(), home, minimisedOnTv, cloaked, AppOnDesk()];

        var back = WindowRules.WindowsToReturnToDesk(all, _layout, w => w.Handle == 10).Select(w => w.Handle).ToArray();
        Assert.Equal([(nint)2, 11], back);
    }

    [Fact]
    public void Game_running_and_game_on_tv()
    {
        Assert.True(_rules.IsGameRunning([AppOnDesk(), GameOnDesk() with { IsMinimized = true }]));
        Assert.False(_rules.IsGameRunning([AppOnDesk(), AppOnTv()]));

        Assert.True(_rules.IsGameOnTv([GameOnTv()], _layout));
        Assert.False(_rules.IsGameOnTv([GameOnDesk()], _layout));
        Assert.False(_rules.IsGameOnTv([GameOnTv() with { IsMinimized = true }], _layout));
        Assert.False(_rules.IsGameOnTv([GameOnTv()], Layout(tvConnected: false)));
    }

    [Fact]
    public void Game_sent_to_the_desk_by_tv_mode_off_still_counts_as_on_the_tv()
    {
        // TV mode off remembers the games on the TV (not minimised ones, nothing without a TV).
        Assert.Equal([(nint)2], _rules.GameWindowsOnTv([GameOnTv(), GameOnDesk(), AppOnTv(handle: 4)], _layout));
        Assert.Empty(_rules.GameWindowsOnTv([GameOnTv() with { IsMinimized = true }], _layout));
        Assert.Empty(_rules.GameWindowsOnTv([GameOnTv()], Layout(tvConnected: false)));

        // The TV comes back: that game is at the desk now, but the player is still in it.
        IReadOnlySet<nint> sent = new HashSet<nint> { 2 };
        Assert.True(_rules.IsGameOnTv([GameOnDesk(handle: 2)], _layout, sent));
        Assert.True(_rules.IsGameOnTv([GameOnDesk(handle: 2) with { IsMinimized = true }], _layout, sent));
        // A game that was already at the desk, or a closed one, doesn't block.
        Assert.False(_rules.IsGameOnTv([GameOnDesk(handle: 1)], _layout, sent));
        Assert.False(_rules.IsGameOnTv([AppOnDesk(handle: 2)], _layout, sent));
        Assert.False(_rules.IsGameOnTv([GameOnDesk(handle: 1)], _layout, new HashSet<nint>()));
    }

    [Fact]
    public void Keep_active_targets_are_games_and_home_on_the_tv_from_other_processes()
    {
        WindowInfo home = AppOnTv(@"C:\Playnite\Playnite.FullscreenApp.exe", handle: 10, pid: 900);
        WindowInfo[] all = [GameOnTv(pid: 200), home, AppOnTv(pid: 400), GameOnDesk(pid: 100)];

        var targets = _rules.KeepActiveTargets(all, _layout, activeProcessId: 300, overlayOpen: false, w => w.Handle == 10)
            .Select(w => w.ProcessId).ToArray();
        // A game is on the TV: only the game. The console home behind it stays inactive.
        Assert.Equal([200], targets);
        // Also when that game is the active program itself (the player is in it).
        Assert.Empty(_rules.KeepActiveTargets(all, _layout, activeProcessId: 200, overlayOpen: false, w => w.Handle == 10));
        // No game on the TV: the console home is told.
        WindowInfo[] noGame = [home, AppOnTv(pid: 400), GameOnDesk(pid: 100)];
        Assert.Equal([900], _rules.KeepActiveTargets(noGame, _layout, 300, overlayOpen: false, w => w.Handle == 10)
            .Select(w => w.ProcessId).ToArray());

        // The active program itself isn't sent fake activation.
        Assert.DoesNotContain(_rules.KeepActiveTargets(all, _layout, activeProcessId: 200, false, NotHome), w => w.ProcessId == 200);
        // Overlay open: the overlay has the controller, leave the game inactive.
        Assert.Empty(_rules.KeepActiveTargets(all, _layout, 300, overlayOpen: true, NotHome));
    }

    [Fact]
    public void A_minimised_game_is_not_told_it_is_active()
    {
        // An exclusive-fullscreen game that was switched away from is minimised: "you are active" would make it
        // take the screen back while it isn't in front.
        WindowInfo minimised = GameOnTv(pid: 200) with { IsMinimized = true };
        Assert.Empty(_rules.KeepActiveTargets([minimised], _layout, activeProcessId: 300, overlayOpen: false, NotHome));
    }
}
