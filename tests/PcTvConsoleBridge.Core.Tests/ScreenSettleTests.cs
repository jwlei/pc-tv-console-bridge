using PcTvConsoleBridge.Core.Geometry;
using static PcTvConsoleBridge.Core.Tests.TestScreens;

namespace PcTvConsoleBridge.Core.Tests;

public class ScreenSettleTests
{
    private static readonly TimeSpan T0 = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(150);

    // After "TV as main display": the TV at 0,0 and primary, the desk to its left.
    private static readonly DisplayScreen TvMain = TvScreen with { Bounds = new(0, 0, 3840, 2160), IsPrimary = true };
    private static readonly DisplayScreen DeskBeside = DeskScreen with { Bounds = new(-2560, 0, 0, 1440), IsPrimary = false };

    [Fact]
    public void Ready_once_the_tv_is_main_and_the_screens_stay_the_same()
    {
        var settle = new ScreenSettle(TvId, tvMustBeMain: true);
        Assert.False(settle.Update([DeskScreen, TvScreen], T0));                     // still the old layout
        Assert.False(settle.Update([TvMain, DeskBeside], T0 + Step));                // new layout, just seen
        Assert.False(settle.Update([TvMain, DeskBeside], T0 + Step + TimeSpan.FromMilliseconds(500)));
        Assert.True(settle.Update([TvMain, DeskBeside], T0 + Step + ScreenSettle.Quiet));
    }

    [Fact]
    public void A_change_in_the_order_starts_the_wait_again()
    {
        var settle = new ScreenSettle(TvId, tvMustBeMain: true);
        settle.Update([TvMain, DeskBeside], T0);
        Assert.False(settle.Update([DeskBeside, TvMain], T0 + ScreenSettle.Quiet));  // Windows reordered the list
        Assert.True(settle.Update([DeskBeside, TvMain], T0 + ScreenSettle.Quiet * 2));
    }

    [Fact]
    public void Never_ready_while_the_tv_is_missing_or_not_yet_main()
    {
        var settle = new ScreenSettle(TvId, tvMustBeMain: true);
        settle.Update([DeskScreen], T0);
        Assert.False(settle.Update([DeskScreen], T0 + TimeSpan.FromSeconds(5)));
        var stale = new ScreenSettle(TvId, tvMustBeMain: true);
        stale.Update([DeskScreen, TvScreen], T0);
        Assert.False(stale.Update([DeskScreen, TvScreen], T0 + TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Tv_need_not_be_main_when_only_hdr_changed()
    {
        var settle = new ScreenSettle(TvId, tvMustBeMain: false);
        settle.Update([DeskScreen, TvScreen], T0);
        Assert.True(settle.Update([DeskScreen, TvScreen], T0 + ScreenSettle.Quiet));
    }
}
