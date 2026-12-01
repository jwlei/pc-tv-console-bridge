using PcTvConsoleBridge.Core.Tv;

namespace PcTvConsoleBridge.Core.Tests;

public class ConsoleHomeRulesTests
{
    [Theory]
    [InlineData(true, false, true, true)]     // controller on, no game → open
    [InlineData(false, false, true, false)]   // no controller (watching a movie) → don't
    [InlineData(true, true, true, false)]     // game on the TV → never over it
    [InlineData(false, false, false, true)]   // controller rule turned off → open
    [InlineData(false, true, false, false)]
    public void Open_on_switch_to_pc(bool controller, bool gameOnTv, bool requireController, bool expected)
    {
        Assert.Equal(expected, ConsoleHomeRules.OpenOnSwitchToPc(controller, gameOnTv, requireController));
    }

    [Fact]
    public void Guide_with_tv_off_does_nothing()
    {
        GuideDecision d = ConsoleHomeRules.OnGuidePressed(tvModeOn: false, () => false, gameRunning: false);
        Assert.False(d.TurnTvModeOn);
        Assert.False(d.OpenConsoleHome);
    }

    [Fact]
    public void Guide_with_tv_on_turns_tv_mode_on_and_opens_home()
    {
        GuideDecision d = ConsoleHomeRules.OnGuidePressed(tvModeOn: false, () => true, gameRunning: false);
        Assert.True(d.TurnTvModeOn);
        Assert.True(d.OpenConsoleHome);
    }

    [Fact]
    public void Guide_never_opens_home_over_a_running_game()
    {
        GuideDecision d = ConsoleHomeRules.OnGuidePressed(tvModeOn: false, () => true, gameRunning: true);
        Assert.True(d.TurnTvModeOn);
        Assert.False(d.OpenConsoleHome);
    }

    [Fact]
    public void Guide_in_tv_mode_does_not_ping_the_tv()
    {
        bool asked = false;
        GuideDecision d = ConsoleHomeRules.OnGuidePressed(tvModeOn: true, () => asked = true, gameRunning: false);
        Assert.False(asked);
        Assert.False(d.TurnTvModeOn);
        Assert.True(d.OpenConsoleHome);
    }

    [Fact]
    public void Guide_tracker_reports_one_press_per_push_with_cooldown()
    {
        var t = new GuideButtonTracker();
        static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

        Assert.False(t.Update(false, Ms(0)));
        Assert.True(t.Update(true, Ms(100)));     // pressed
        Assert.False(t.Update(true, Ms(200)));    // held
        Assert.False(t.Update(false, Ms(300)));
        Assert.False(t.Update(true, Ms(1000)));   // again within 3 s: ignored
        Assert.False(t.Update(false, Ms(1100)));
        Assert.True(t.Update(true, Ms(3200)));    // after the cooldown
    }
}
