using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Core.Windows;

namespace PcTvConsoleBridge.Core.Tests;

public class TvMainGuardTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void Nothing_to_do_while_the_tv_is_main_or_not_listed()
    {
        var guard = new TvMainGuard();
        Assert.Equal(TvMainAction.Nothing, guard.Check(tvInLayout: true, tvIsMain: true, S(0)));
        Assert.Equal(TvMainAction.Nothing, guard.Check(tvInLayout: false, tvIsMain: false, S(10)));
    }

    [Fact]
    public void A_lost_main_display_is_put_back_once_it_has_lasted()
    {
        var guard = new TvMainGuard();
        Assert.Equal(TvMainAction.Nothing, guard.Check(true, false, S(0)));   // may be Windows mid-change
        Assert.Equal(TvMainAction.Reapply, guard.Check(true, false, S(2)));
        Assert.Equal(TvMainAction.Nothing, guard.Check(true, true, S(4)));    // it worked
    }

    [Fact]
    public void A_short_blip_is_ignored()
    {
        var guard = new TvMainGuard();
        Assert.Equal(TvMainAction.Nothing, guard.Check(true, false, S(0)));
        Assert.Equal(TvMainAction.Nothing, guard.Check(true, true, S(1)));
        Assert.Equal(TvMainAction.Nothing, guard.Check(true, false, S(100)));   // timed from this new loss
    }

    [Fact]
    public void Gives_up_once_after_too_many_tries_and_starts_again_later()
    {
        var guard = new TvMainGuard();
        double t = 0;
        for (int i = 0; i < TvMainGuard.MaxTries; i++)
        {
            guard.Check(true, false, S(t));
            Assert.Equal(TvMainAction.Reapply, guard.Check(true, false, S(t += 2)));
            t += 2;
        }
        guard.Check(true, false, S(t));
        Assert.Equal(TvMainAction.GiveUp, guard.Check(true, false, S(t += 2)));
        Assert.Equal(TvMainAction.Nothing, guard.Check(true, false, S(t += 2)));   // said once

        t += TvMainGuard.Window.TotalSeconds;   // the earlier tries are old now
        Assert.Equal(TvMainAction.Reapply, guard.Check(true, false, S(t)));
    }

    [Fact]
    public void Reset_forgets_the_tries()
    {
        var guard = new TvMainGuard();
        double t = 0;
        for (int i = 0; i < TvMainGuard.MaxTries; i++)
        {
            guard.Check(true, false, S(t));
            guard.Check(true, false, S(t += 2));
        }
        guard.Reset();
        guard.Check(true, false, S(t += 2));
        Assert.Equal(TvMainAction.Reapply, guard.Check(true, false, S(t + 2)));
    }
}

public class PutBackLimitTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void A_window_that_keeps_leaving_the_tv_is_left_alone_after_a_few_moves()
    {
        var limit = new PutBackLimit();
        for (int i = 0; i < PutBackLimit.MaxMoves; i++)
        {
            Assert.Equal(PutBack.Move, limit.Next(7, S(i * 5)));
        }
        Assert.Equal(PutBack.GiveUpNow, limit.Next(7, S(20)));
        Assert.Equal(PutBack.LeaveAlone, limit.Next(7, S(25)));
        Assert.True(limit.IsLeftAlone(7));
        Assert.Equal(PutBack.Move, limit.Next(8, S(25)));   // other windows aren't affected
    }

    [Fact]
    public void Moves_far_apart_never_add_up()
    {
        var limit = new PutBackLimit();
        for (int i = 0; i < 10; i++)
        {
            Assert.Equal(PutBack.Move, limit.Next(7, S(i * 60)));   // an emulator re-placing its window now and then
        }
    }

    [Fact]
    public void A_closed_window_and_a_new_tv_mode_start_fresh()
    {
        var limit = new PutBackLimit();
        for (int i = 0; i <= PutBackLimit.MaxMoves; i++)
        {
            limit.Next(7, S(i));
        }
        limit.Forget(7);
        Assert.Equal(PutBack.Move, limit.Next(7, S(10)));

        for (int i = 0; i <= PutBackLimit.MaxMoves; i++)
        {
            limit.Next(9, S(i));
        }
        limit.Reset();
        Assert.False(limit.IsLeftAlone(9));
    }
}

public class SatelliteFocusTests
{
    [Fact]
    public void The_overlay_is_focused_even_over_a_game()
    {
        Assert.True(SatelliteFocus.Wanted(isOverlay: true, overlayOpen: true, alreadyInFront: false, gameInFront: true));
    }

    [Fact]
    public void Other_windows_never_take_the_focus_from_a_game_or_from_the_overlay()
    {
        Assert.False(SatelliteFocus.Wanted(isOverlay: false, overlayOpen: false, alreadyInFront: false, gameInFront: true));
        Assert.False(SatelliteFocus.Wanted(isOverlay: false, overlayOpen: true, alreadyInFront: false, gameInFront: false));
        Assert.True(SatelliteFocus.Wanted(isOverlay: false, overlayOpen: false, alreadyInFront: false, gameInFront: false));
    }

    [Fact]
    public void A_window_that_is_in_front_already_is_left_alone()
    {
        Assert.False(SatelliteFocus.Wanted(isOverlay: true, overlayOpen: true, alreadyInFront: true, gameInFront: false));
    }
}
