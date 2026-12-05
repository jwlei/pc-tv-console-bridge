using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;

namespace PcTvConsoleBridge.Core.Tests;

public class ActionPlannerTests
{
    private static readonly ActionSettings Defaults = new();

    private static ActionContext Ctx(bool tvMode = false, bool answers = true, bool pad = true, bool gameRunning = false,
        bool gameOnTv = false, bool home = true) => new(tvMode, answers, pad, gameRunning, gameOnTv, home);

    private static ActionPlan Plan(ActionTrigger t, ActionContext c, ActionSettings? s = null) =>
        ActionPlanner.Plan(t, (s ?? Defaults).For(t), c);

    // ---- defaults = the original script's behaviour ----

    [Fact]
    public void Switch_to_pc_turns_tv_mode_on_and_opens_home_with_a_controller()
    {
        ActionPlan p = Plan(ActionTrigger.TvSwitchedToPc, Ctx());
        Assert.True(p.SetTvMode);
        Assert.True(p.OpenHome);
    }

    [Fact]
    public void Switch_to_pc_without_a_controller_does_not_open_home()
    {
        ActionPlan p = Plan(ActionTrigger.TvSwitchedToPc, Ctx(pad: false));
        Assert.True(p.SetTvMode);
        Assert.False(p.OpenHome);
    }

    [Fact]
    public void Switch_to_pc_with_a_game_on_the_tv_does_not_open_home_but_a_desk_game_does_not_block()
    {
        Assert.False(Plan(ActionTrigger.TvSwitchedToPc, Ctx(gameRunning: true, gameOnTv: true)).OpenHome);
        Assert.True(Plan(ActionTrigger.TvSwitchedToPc, Ctx(gameRunning: true, gameOnTv: false)).OpenHome);
    }

    [Theory]
    [InlineData(ActionTrigger.TvLeftPc)]
    [InlineData(ActionTrigger.TvTurnedOff)]
    public void Leaving_turns_tv_mode_off_and_closes_home_unless_a_game_runs(ActionTrigger t)
    {
        ActionPlan p = Plan(t, Ctx(tvMode: true));
        Assert.False(p.SetTvMode);
        Assert.True(p.CloseHome);
        Assert.False(p.CloseHomeAfterGame);
        ActionPlan withGame = Plan(t, Ctx(tvMode: true, gameRunning: true));
        Assert.False(withGame.CloseHome);          // closing it now would stop the game's playtime count…
        Assert.True(withGame.CloseHomeAfterGame);  // …so it goes when the game ends (else it pops up at the desk)
    }

    [Fact]
    public void Xbox_button_with_the_tv_off_does_nothing()
    {
        ActionPlan p = Plan(ActionTrigger.XboxButton, Ctx(answers: false));
        Assert.Null(p.SetTvMode);
        Assert.False(p.OpenHome);
    }

    [Fact]
    public void Xbox_button_turns_tv_mode_on_and_opens_home_but_never_over_a_game()
    {
        ActionPlan p = Plan(ActionTrigger.XboxButton, Ctx());
        Assert.True(p.SetTvMode);
        Assert.True(p.OpenHome);
        ActionPlan game = Plan(ActionTrigger.XboxButton, Ctx(gameRunning: true));
        Assert.True(game.SetTvMode);
        Assert.False(game.OpenHome);
    }

    [Fact]
    public void Held_does_nothing_by_default_and_the_button_acts_on_press()
    {
        ActionPlan p = Plan(ActionTrigger.XboxButtonHeld, Ctx());
        Assert.Null(p.SetTvMode);
        Assert.False(p.OpenHome || p.CloseHome);
        Assert.False(Defaults.UsesHold);
    }

    // ---- user choices ----

    [Fact]
    public void Toggle_and_close_on_hold()
    {
        ActionSettings s = Defaults.With(ActionTrigger.XboxButtonHeld, new TriggerActions { TvMode = TvModeAction.Toggle, Home = HomeAction.CloseToBackground });
        Assert.True(s.UsesHold);
        Assert.False(Plan(ActionTrigger.XboxButtonHeld, Ctx(tvMode: true), s).SetTvMode);
        Assert.True(Plan(ActionTrigger.XboxButtonHeld, Ctx(tvMode: false), s).SetTvMode);
        Assert.True(Plan(ActionTrigger.XboxButtonHeld, Ctx(tvMode: true), s).CloseHome);
    }

    [Fact]
    public void Keep_tv_mode_when_the_tv_leaves_and_lock_the_mouse_on_switch()
    {
        ActionSettings s = Defaults
            .With(ActionTrigger.TvLeftPc, new TriggerActions { TvMode = TvModeAction.NoChange })
            .With(ActionTrigger.TvSwitchedToPc, Defaults.TvSwitchedToPc with { MouseLock = MouseLockAction.Lock });
        Assert.Null(Plan(ActionTrigger.TvLeftPc, Ctx(tvMode: true), s).SetTvMode);
        Assert.True(Plan(ActionTrigger.TvSwitchedToPc, Ctx(), s).SetMouseLock);
    }

    [Fact]
    public void Opening_without_conditions_and_with_the_tv_off()
    {
        ActionSettings s = Defaults
            .With(ActionTrigger.TvSwitchedToPc, Defaults.TvSwitchedToPc with { OnlyWithController = false, NotOverGame = false })
            .With(ActionTrigger.XboxButton, Defaults.XboxButton with { OnlyWhenTvOn = false });
        Assert.True(Plan(ActionTrigger.TvSwitchedToPc, Ctx(pad: false, gameOnTv: true), s).OpenHome);
        Assert.True(Plan(ActionTrigger.XboxButton, Ctx(answers: false), s).OpenHome);
    }

    [Fact]
    public void No_console_home_configured_means_no_home_action()
    {
        ActionPlan p = Plan(ActionTrigger.XboxButton, Ctx(home: false));
        Assert.True(p.SetTvMode);
        Assert.False(p.OpenHome);
    }

    [Fact]
    public void Turn_on_when_already_on_changes_nothing()
    {
        Assert.Null(Plan(ActionTrigger.TvSwitchedToPc, Ctx(tvMode: true)).SetTvMode);
    }

    // ---- choices, descriptions, validation ----

    [Fact]
    public void Defaults_and_every_offered_choice_are_valid()
    {
        foreach (TriggerInfo t in TriggerInfo.All)
        {
            Assert.True(TriggerChoices.IsValid(t.Trigger, Defaults.For(t.Trigger)), t.Title);
            foreach (TvModeAction m in TriggerChoices.TvMode(t.Trigger))
            {
                foreach (HomeAction h in TriggerChoices.Home(t.Trigger))
                {
                    Assert.True(TriggerChoices.IsValid(t.Trigger, new TriggerActions { TvMode = m, Home = h }));
                }
            }
        }
        Assert.Empty(SettingsValidator.Validate(new AppSettings()));
    }

    [Fact]
    public void A_choice_that_does_not_fit_the_trigger_is_reported()
    {
        var s = new AppSettings { Actions = Defaults.With(ActionTrigger.TvLeftPc, new TriggerActions { Home = HomeAction.Open }) };
        Assert.Contains(SettingsValidator.Validate(s), e => e.StartsWith("Actions:", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_trigger_is_described_once_and_available_where_it_can_happen()
    {
        Assert.Equal(Enum.GetValues<ActionTrigger>().Length, TriggerInfo.All.Select(i => i.Trigger).Distinct().Count());
        Assert.True(TriggerInfo.Of(ActionTrigger.TvLeftPc).AvailableWith(TvDetection.AndroidTvAdb));
        Assert.False(TriggerInfo.Of(ActionTrigger.TvLeftPc).AvailableWith(TvDetection.PingOnly));
        Assert.False(TriggerInfo.Of(ActionTrigger.TvSwitchedToPc).AvailableWith(TvDetection.Manual));
        Assert.True(TriggerInfo.Of(ActionTrigger.XboxButton).AvailableWith(TvDetection.Manual));
    }
}

public class GuideButtonTrackerTests
{
    private static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void Without_hold_a_press_counts_on_the_way_down_once_with_cooldown()
    {
        var t = new GuideButtonTracker();
        Assert.Equal(GuideEvent.None, t.Update(false, Ms(0)));
        Assert.Equal(GuideEvent.Pressed, t.Update(true, Ms(100)));
        Assert.Equal(GuideEvent.None, t.Update(true, Ms(2000)));     // held: nothing more
        Assert.Equal(GuideEvent.None, t.Update(false, Ms(2100)));
        Assert.Equal(GuideEvent.None, t.Update(true, Ms(2500)));     // within 3 s cooldown
        Assert.Equal(GuideEvent.None, t.Update(false, Ms(2600)));
        Assert.Equal(GuideEvent.Pressed, t.Update(true, Ms(3200)));
    }

    [Fact]
    public void With_hold_a_short_press_counts_on_release()
    {
        var t = new GuideButtonTracker();
        Assert.Equal(GuideEvent.None, t.Update(true, Ms(0), detectHold: true));
        Assert.Equal(GuideEvent.None, t.Update(true, Ms(500), detectHold: true));
        Assert.Equal(GuideEvent.Pressed, t.Update(false, Ms(600), detectHold: true));
    }

    [Fact]
    public void With_hold_holding_one_second_is_a_hold_and_release_adds_nothing()
    {
        var t = new GuideButtonTracker();
        Assert.Equal(GuideEvent.None, t.Update(true, Ms(0), detectHold: true));
        Assert.Equal(GuideEvent.None, t.Update(true, Ms(900), detectHold: true));
        Assert.Equal(GuideEvent.Held, t.Update(true, Ms(1000), detectHold: true));
        Assert.Equal(GuideEvent.None, t.Update(true, Ms(1500), detectHold: true));
        Assert.Equal(GuideEvent.None, t.Update(false, Ms(1600), detectHold: true));
    }

    [Fact]
    public void Summary_says_what_was_done()
    {
        var plan = new ActionPlan(true, true, false, null, "console home to the front");
        Assert.True(plan.DoesSomething);
        Assert.Equal("TV mode on · console home to the front", plan.Summary);
        Assert.Equal("TV mode off · mouse unlocked", new ActionPlan(false, false, false, false, ActionPlan.NoHomeAction).Summary);
    }

    [Fact]
    public void Summary_says_why_nothing_was_done()
    {
        ActionPlan noPad = ActionPlan.Nothing("no controller connected, console home not opened");
        Assert.False(noPad.DoesSomething);
        Assert.Equal("no controller connected, console home not opened", noPad.Summary);
        Assert.Equal("nothing to do", ActionPlan.Nothing(ActionPlan.NoHomeAction).Summary);
        Assert.True(new ActionPlan(null, false, false, null, "waking the TV", WakeTv: true).DoesSomething);
    }
}
