using PcTvConsoleBridge.Core.Tv;

namespace PcTvConsoleBridge.Core.Tests;

public class TvDisconnectTests
{
    private static readonly DisconnectContext Idle = new(TvMode: false, TvInLayout: true, LastCheck: TvObservation.NoAnswer,
        SinceTvModeOff: TimeSpan.FromMinutes(1), HomeOnTv: false, HomeBusy: false, GameOnTv: false);

    [Fact]
    public void Tv_off_or_on_another_input_is_disconnected()
    {
        Assert.Null(TvDisconnect.WhyNot(Idle));
        Assert.Null(TvDisconnect.WhyNot(Idle with { LastCheck = new TvObservation(true, PcInput.NotShown) }));
        Assert.Null(TvDisconnect.WhyNot(Idle with { SinceTvModeOff = null }));   // TV mode never on since the start
    }

    [Fact]
    public void Tv_showing_the_pc_or_unknown_input_stays()
    {
        Assert.NotNull(TvDisconnect.WhyNot(Idle with { LastCheck = new TvObservation(true, PcInput.Shown) }));
        Assert.NotNull(TvDisconnect.WhyNot(Idle with { LastCheck = new TvObservation(true, PcInput.Unknown) }));
        Assert.NotNull(TvDisconnect.WhyNot(Idle with { LastCheck = null }));
    }

    [Fact]
    public void Tv_mode_windows_still_returning_or_the_home_or_a_game_on_the_tv_wait()
    {
        Assert.NotNull(TvDisconnect.WhyNot(Idle with { TvMode = true }));
        Assert.NotNull(TvDisconnect.WhyNot(Idle with { TvInLayout = false }));
        Assert.NotNull(TvDisconnect.WhyNot(Idle with { SinceTvModeOff = TvDisconnect.AfterTvModeOff - TimeSpan.FromSeconds(1) }));
        Assert.NotNull(TvDisconnect.WhyNot(Idle with { HomeBusy = true }));
        Assert.NotNull(TvDisconnect.WhyNot(Idle with { HomeOnTv = true }));
        Assert.NotNull(TvDisconnect.WhyNot(Idle with { GameOnTv = true }));
    }
}
