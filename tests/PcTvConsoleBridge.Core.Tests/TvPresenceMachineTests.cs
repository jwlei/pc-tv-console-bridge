using PcTvConsoleBridge.Core.Tv;

namespace PcTvConsoleBridge.Core.Tests;

public class TvPresenceMachineTests
{
    private static readonly TvObservation OnPc = new(true, PcInput.Shown);
    private static readonly TvObservation Elsewhere = new(true, PcInput.NotShown);
    private static readonly TvObservation CantAsk = new(true, PcInput.Unknown);
    private static readonly TvObservation Off = TvObservation.NoAnswer;

    private readonly TvPresenceMachine _m = new();
    private bool _tvMode;
    private TimeSpan _now;

    /// <summary>One check 3 s after the previous one; applies the decision to TV mode like the app does.</summary>
    private TvPresenceDecision Check(TvObservation o)
    {
        _now += TimeSpan.FromSeconds(3);
        TvPresenceDecision d = _m.Evaluate(o, _tvMode, _now);
        if (d.TurnTvModeOn)
        {
            _tvMode = true;
        }
        if (d.TurnTvModeOff is not null)
        {
            _tvMode = false;
        }
        return d;
    }

    [Fact]
    public void Switching_to_the_pc_turns_tv_mode_on_and_reports_the_switch_once()
    {
        TvPresenceDecision first = Check(OnPc);
        Assert.True(first.TurnTvModeOn);
        Assert.True(first.SwitchedToPc);

        Assert.True(Check(OnPc).IsNothing);
    }

    [Fact]
    public void Leaving_the_pc_input_turns_tv_mode_off_after_the_delay()
    {
        Check(OnPc);
        Assert.True(Check(Elsewhere).IsNothing);   // t=0: starts waiting
        Assert.True(Check(Elsewhere).IsNothing);   // 3 s
        Assert.True(Check(Elsewhere).IsNothing);   // 6 s
        Assert.True(Check(Elsewhere).IsNothing);   // 9 s
        TvPresenceDecision d = Check(Elsewhere);   // 12 s ≥ 10 s
        Assert.Equal(TvModeOffReason.TvLeftPcInput, d.TurnTvModeOff);
        Assert.False(_tvMode);
    }

    [Fact]
    public void Coming_back_before_the_delay_keeps_tv_mode_on_and_reports_a_new_switch()
    {
        Check(OnPc);
        Check(Elsewhere);
        Check(Elsewhere);
        TvPresenceDecision back = Check(OnPc);
        Assert.False(back.TurnTvModeOn);           // still on
        Assert.True(back.SwitchedToPc);            // the console home may open again
        Assert.True(_tvMode);

        for (int i = 0; i < 3; i++)
        {
            Assert.Null(Check(Elsewhere).TurnTvModeOff);   // timer restarted from zero
        }
    }

    [Fact]
    public void One_lost_ping_is_ignored()
    {
        Check(OnPc);
        Assert.True(Check(Off).IsNothing);
        Assert.True(Check(OnPc).IsNothing);        // not a new switch: the lost ping didn't count
        Assert.True(_tvMode);
    }

    [Fact]
    public void Turning_the_tv_off_turns_tv_mode_off_with_reason_turned_off()
    {
        Check(OnPc);
        TvPresenceDecision? off = null;
        for (int i = 0; i < 10 && off?.TurnTvModeOff is null; i++)
        {
            off = Check(Off);
        }
        Assert.Equal(TvModeOffReason.TvTurnedOff, off!.TurnTvModeOff);
    }

    [Fact]
    public void Unknown_input_changes_nothing()
    {
        Check(OnPc);
        for (int i = 0; i < 10; i++)
        {
            Assert.True(Check(CantAsk).IsNothing);
        }
        Assert.True(_tvMode);
        Assert.True(Check(OnPc).IsNothing);        // still the same visit
    }

    [Fact]
    public void Tv_mode_switched_on_by_hand_stays_on_while_the_tv_answers()
    {
        _tvMode = true;                            // user's hotkey, TV on another input
        for (int i = 0; i < 20; i++)
        {
            Assert.True(Check(Elsewhere).IsNothing);
        }
        Assert.True(_tvMode);
    }

    [Fact]
    public void Tv_mode_switched_on_by_hand_turns_off_when_the_tv_turns_off()
    {
        _tvMode = true;
        Check(Elsewhere);
        TvPresenceDecision? off = null;
        for (int i = 0; i < 10 && off?.TurnTvModeOff is null; i++)
        {
            off = Check(Off);
        }
        Assert.Equal(TvModeOffReason.TvTurnedOff, off!.TurnTvModeOff);
    }

    [Fact]
    public void Tv_mode_switched_off_by_hand_stays_off_until_the_tv_leaves_and_comes_back()
    {
        Check(OnPc);
        _tvMode = false;                           // user switched it off while the PC is shown
        for (int i = 0; i < 5; i++)
        {
            Assert.False(Check(OnPc).TurnTvModeOn);
        }

        Check(Elsewhere);                          // TV goes elsewhere…
        Assert.True(Check(OnPc).TurnTvModeOn);     // …and back: on again
    }

    [Fact]
    public void Off_delay_is_configurable()
    {
        var m = new TvPresenceMachine(new TvPresenceOptions { OffDelay = TimeSpan.Zero });
        m.Evaluate(OnPc, false, TimeSpan.FromSeconds(1));
        Assert.True(m.Evaluate(Elsewhere, true, TimeSpan.FromSeconds(2)).IsNothing);   // starts waiting
        Assert.NotNull(m.Evaluate(Elsewhere, true, TimeSpan.FromSeconds(3)).TurnTvModeOff);
    }

    [Fact]
    public void Invalid_options_are_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TvPresenceMachine(new TvPresenceOptions { OffDelay = TimeSpan.FromSeconds(-1) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TvPresenceMachine(new TvPresenceOptions { MissesBeforeOff = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => _m.UseOptions(new TvPresenceOptions { OffDelay = TimeSpan.FromSeconds(-1) }));
    }

    // A settings change (or waking from sleep) gives the machine new options mid-visit. It must still know that TV
    // mode is on because the TV showed the PC: once it was rebuilt instead, and TV mode stayed on after the TV left.

    [Fact]
    public void New_options_keep_tv_mode_turning_off_when_the_tv_leaves()
    {
        Check(OnPc);
        _m.UseOptions(new TvPresenceOptions { OffDelay = TimeSpan.FromSeconds(5) });
        Assert.True(Check(Elsewhere).IsNothing);   // starts waiting
        Assert.True(Check(Elsewhere).IsNothing);   // 3 s
        Assert.Equal(TvModeOffReason.TvLeftPcInput, Check(Elsewhere).TurnTvModeOff);   // 6 s ≥ 5 s: the new delay
    }

    [Fact]
    public void New_options_dont_report_a_new_switch_to_the_pc()
    {
        Check(OnPc);
        _m.UseOptions(new TvPresenceOptions());
        Assert.True(Check(OnPc).IsNothing);   // still the same visit: the console home isn't opened again
    }
}
