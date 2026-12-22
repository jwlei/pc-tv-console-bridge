using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using static PcTvConsoleBridge.Core.Tests.TestScreens;

namespace PcTvConsoleBridge.Core.Tests;

public class RetryPaceTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
    private readonly RetryPace _pace = new(S(5), S(60));

    [Fact]
    public void Tries_at_once_then_waits_longer_after_each_failure()
    {
        Assert.True(_pace.Due(S(0)));
        _pace.Failed(S(0));
        Assert.False(_pace.Due(S(4)));
        Assert.True(_pace.Due(S(5)));

        _pace.Failed(S(5));
        Assert.False(_pace.Due(S(64)));
        Assert.True(_pace.Due(S(65)));
    }

    [Fact]
    public void Never_gives_up_the_last_wait_repeats()
    {
        for (int i = 0; i < 20; i++)
        {
            _pace.Failed(S(i * 60));
        }
        Assert.False(_pace.Due(S(19 * 60 + 59)));
        Assert.True(_pace.Due(S(20 * 60)));
    }

    [Fact]
    public void Reset_tries_at_once_again()
    {
        _pace.Failed(S(0));
        _pace.Reset();
        Assert.True(_pace.Due(S(1)));
    }
}

public class DeskWithoutTvTests
{
    private static readonly (string?, ScreenPoint) Side = (SideId, new ScreenPoint(-4480, 0));
    private static readonly (string?, ScreenPoint) Desk = (DeskId, new ScreenPoint(-2560, 0));

    [Fact]
    public void The_known_desk_main_display_takes_the_place_of_the_tv()
    {
        Assert.Equal(new ScreenPoint(-2560, 0), DeskWithoutTv.Shift([Side, Desk], DeskId));
        Assert.Equal(new ScreenPoint(-4480, 0), DeskWithoutTv.Shift([Side, Desk], SideId.ToLowerInvariant()));
    }

    [Fact]
    public void Nothing_moves_when_a_desk_screen_is_the_main_display_already()
    {
        Assert.Equal(default, DeskWithoutTv.Shift([Side, (DeskId, new ScreenPoint(0, 0))], SideId));
        Assert.Equal(default, DeskWithoutTv.Shift([], DeskId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("GONE001")]
    public void Without_a_known_desk_main_display_the_nearest_screen_is_taken(string? deskMain)
    {
        Assert.Equal(new ScreenPoint(-2560, 0), DeskWithoutTv.Shift([Side, Desk], deskMain));
    }
}

public class TvStatusTests
{
    [Fact]
    public void Says_what_the_tv_does()
    {
        Assert.Equal("TV is off (not answering)", TvStatus.For(TvObservation.NoAnswer, TvDetection.AndroidTvAdb));
        Assert.Equal("TV is showing the PC", TvStatus.For(new(true, PcInput.Shown), TvDetection.AndroidTvAdb));
        Assert.Equal("TV is on another input", TvStatus.For(new(true, PcInput.NotShown), TvDetection.Roku));
    }

    [Theory]
    [InlineData(TvDetection.AndroidTvAdb, "(ADB)")]
    [InlineData(TvDetection.Roku, "(Roku)")]
    [InlineData(TvDetection.LgWebOs, "(LG webOS)")]
    [InlineData(TvDetection.Cec, "(HDMI-CEC)")]
    public void A_failed_question_names_the_method_in_use(TvDetection detection, string expected)
    {
        Assert.EndsWith(expected, TvStatus.For(new(true, PcInput.Unknown), detection), StringComparison.Ordinal);
    }
}
