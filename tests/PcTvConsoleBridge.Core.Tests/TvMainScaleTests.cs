using PcTvConsoleBridge.Core.Tv;

namespace PcTvConsoleBridge.Core.Tests;

public class TvMainScaleTests
{
    private static readonly DateTime TvMainOn = new(2026, 12, 6, 10, 50, 49);
    private static readonly TvMainPeriod Session = new(TvMainOn, new DateTime(2026, 12, 6, 11, 51, 6));

    [Fact]
    public void Steam_started_by_a_game_launch_while_the_tv_was_main_keeps_its_scaling()
    {
        // The owner's case: Playnite started Steam for a game 1.5 minutes into TV mode.
        Assert.True(TvMainScale.StartedDuring(new DateTime(2026, 12, 6, 10, 52, 14), Session));
        Assert.True(TvMainScale.StartedDuring(Session.Until + TvMainScale.AfterRestore, Session));   // racing the restore
    }

    [Fact]
    public void Started_before_or_after_the_tv_was_main_or_not_running_is_fine()
    {
        Assert.False(TvMainScale.StartedDuring(TvMainOn.AddSeconds(-1), Session));   // read the desk's scaling
        Assert.False(TvMainScale.StartedDuring(Session.Until + TvMainScale.AfterRestore + TimeSpan.FromSeconds(1), Session));
        Assert.False(TvMainScale.StartedDuring(null, Session));
        Assert.False(TvMainScale.StartedDuring(TvMainOn.AddMinutes(5), null));   // the TV wasn't made the main display
    }

    [Fact]
    public void Steam_is_started_first_only_when_the_tv_becomes_main_and_steam_is_installed_but_not_running()
    {
        Assert.True(SteamFirst.ShouldStart(tvBecomesMain: true, steamInstalled: true, steamRunning: false));
        Assert.False(SteamFirst.ShouldStart(tvBecomesMain: true, steamInstalled: true, steamRunning: true));   // already at the desk's scaling
        Assert.False(SteamFirst.ShouldStart(tvBecomesMain: false, steamInstalled: true, steamRunning: false)); // the desk stays main
        Assert.False(SteamFirst.ShouldStart(tvBecomesMain: true, steamInstalled: false, steamRunning: false));
    }

    [Fact]
    public void The_tv_becomes_main_once_steam_has_settled_or_after_the_timeout()
    {
        TimeSpan seen = TimeSpan.FromSeconds(4);
        Assert.False(SteamFirst.DoneWaiting(TimeSpan.FromSeconds(5), webHelperSeenAt: null));
        Assert.False(SteamFirst.DoneWaiting(seen + SteamFirst.Settle - TimeSpan.FromMilliseconds(1), seen));
        Assert.True(SteamFirst.DoneWaiting(seen + SteamFirst.Settle, seen));
        Assert.True(SteamFirst.DoneWaiting(SteamFirst.Timeout, webHelperSeenAt: null));   // updating: go ahead anyway
    }
}
