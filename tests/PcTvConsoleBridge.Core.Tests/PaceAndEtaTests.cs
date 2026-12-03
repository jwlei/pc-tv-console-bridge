using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Tv;

namespace PcTvConsoleBridge.Core.Tests;

/// <summary>How often the TV is checked, and the loading screen's learned time estimate.</summary>
public class PaceAndEtaTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void Checks_are_every_three_seconds_at_rest()
    {
        var pace = new CheckPace();
        Assert.Equal(CheckPace.Normal, pace.Next(S(100)));
        Assert.False(pace.IsFast(S(100)));
    }

    [Fact]
    public void Hurrying_checks_every_second_for_a_while_then_slows_down()
    {
        var pace = new CheckPace();
        pace.Hurry(S(100));
        Assert.Equal(CheckPace.Fast, pace.Next(S(100)));
        Assert.Equal(CheckPace.Fast, pace.Next(S(114)));
        Assert.Equal(CheckPace.Normal, pace.Next(S(115)));
    }

    [Fact]
    public void A_short_hurry_never_cuts_a_longer_one()
    {
        var pace = new CheckPace();
        pace.Hurry(S(100));                 // fast until 115
        pace.Hurry(S(101), S(2));           // would end at 103
        Assert.True(pace.IsFast(S(110)));
        pace.Hurry(S(110));                 // extends to 125
        Assert.True(pace.IsFast(S(120)));
    }

    [Fact]
    public void Without_history_the_defaults_are_used()
    {
        Assert.Equal(LoadingEta.DefaultStart, LoadingEta.Expected([], starting: true));
        Assert.Equal(LoadingEta.DefaultReturn, LoadingEta.Expected([], starting: false));
    }

    [Fact]
    public void The_estimate_is_the_median_so_one_slow_start_does_not_spoil_it()
    {
        Assert.Equal(S(7), LoadingEta.Expected([6, 7, 40], starting: true));
        Assert.Equal(S(6.5), LoadingEta.Expected([6, 7], starting: true));
    }

    [Fact]
    public void History_keeps_the_last_few_plausible_times()
    {
        IReadOnlyList<double> h = [];
        for (int i = 1; i <= 10; i++)
        {
            h = LoadingEta.Add(h, S(i + 2));
        }
        Assert.Equal(LoadingEta.Keep, h.Count);
        Assert.Equal(12, h[^1]);
        Assert.Same(h, LoadingEta.Add(h, S(0.2)));      // too quick to be real (it was already open)
        Assert.Same(h, LoadingEta.Add(h, S(600)));      // left open, not a start
        Assert.Equal(S(3), LoadingEta.Expected([0.1, 3, 900], starting: true));   // bad entries in the file are ignored
    }

    [Fact]
    public void Progress_eases_to_ninety_percent_then_creeps_but_never_finishes()
    {
        TimeSpan expected = S(8);
        Assert.Equal(0, LoadingEta.Progress(TimeSpan.Zero, expected), 3);
        double half = LoadingEta.Progress(S(4), expected);
        Assert.InRange(half, 0.6, 0.8);                                       // ease-out: ahead of linear
        Assert.Equal(0.90, LoadingEta.Progress(expected, expected), 3);
        double later = LoadingEta.Progress(S(20), expected), much = LoadingEta.Progress(S(600), expected);
        Assert.InRange(later, 0.90, 0.97);
        Assert.True(much > later && much < 0.97 + 1e-9);
        Assert.Equal(0, LoadingEta.Progress(S(-1), expected), 3);
    }

    [Fact]
    public void Time_left_reads_naturally()
    {
        TimeSpan expected = S(9);
        Assert.Equal("About 9 s left", LoadingEta.Remaining(TimeSpan.Zero, expected));
        Assert.Equal("About 4 s left", LoadingEta.Remaining(S(5.2), expected));
        Assert.Equal("Almost there", LoadingEta.Remaining(S(8.8), expected));
        Assert.Equal("Almost there", LoadingEta.Remaining(S(12), expected));
        Assert.Equal("Taking a little longer", LoadingEta.Remaining(S(13.5), expected));
    }
}
