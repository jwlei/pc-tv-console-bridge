using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Windows;
using static PcTvConsoleBridge.Core.Tests.TestScreens;

namespace PcTvConsoleBridge.Core.Tests;

public class HomeFillTests
{
    private const string Fs = @"C:\Playnite\Playnite.FullscreenApp.exe";
    private static readonly ScreenRect Tv = TvScreen.Bounds;
    private readonly ScreenLayout _layout = Layout();
    private readonly HomeFill _fill = new();

    private static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);
    private static WindowInfo Home(ScreenRect bounds) => Window(Fs, bounds, TvScreen, 10) with { Title = "Playnite" };

    private bool AfterSettling(WindowInfo w, ScreenLayout? layout = null)
    {
        _fill.ShouldFill(w, layout ?? _layout, Ms(0));
        return _fill.ShouldFill(w, layout ?? _layout, Ms(1000));
    }

    [Fact]
    public void Half_across_two_screens_is_put_back()
    {
        Assert.True(AfterSettling(Home(ScreenRect.FromSize(Tv.Left - Tv.Width / 3, Tv.Top, Tv.Width, Tv.Height))));
    }

    [Fact]
    public void Too_small_or_far_too_big_is_put_back()
    {
        Assert.True(AfterSettling(Home(ScreenRect.FromSize(Tv.Left, Tv.Top, Tv.Width / 3, Tv.Height / 3))));
        Assert.True(AfterSettling(Home(ScreenRect.FromSize(Tv.Left, Tv.Top, Tv.Width * 3, Tv.Height * 3))));
    }

    [Fact]
    public void A_window_that_fills_the_tv_is_left_alone()
    {
        Assert.False(AfterSettling(Home(Tv)));
        Assert.False(AfterSettling(Home(new ScreenRect(Tv.Left - 8, Tv.Top - 8, Tv.Right + 8, Tv.Bottom + 8))));
    }

    [Fact]
    public void A_window_still_moving_is_not_touched_yet()
    {
        Assert.False(_fill.ShouldFill(Home(ScreenRect.FromSize(Tv.Left - 900, Tv.Top, Tv.Width, Tv.Height)), _layout, Ms(0)));
        WindowInfo next = Home(ScreenRect.FromSize(Tv.Left - 500, Tv.Top, Tv.Width, Tv.Height));
        Assert.False(_fill.ShouldFill(next, _layout, Ms(600)));
        Assert.False(_fill.ShouldFill(next, _layout, Ms(900)));
        Assert.True(_fill.ShouldFill(next, _layout, Ms(1100)));
    }

    [Fact]
    public void A_home_on_a_desk_screen_is_left_alone()
    {
        // Moving it to the TV is another rule's job (Playnite is restarted there, so its menus follow).
        Assert.False(AfterSettling(Home(DeskScreen.Bounds) with { ScreenId = DeskId }));
    }

    [Fact]
    public void Minimised_or_without_a_tv_nothing_is_done()
    {
        WindowInfo wrong = Home(ScreenRect.FromSize(Tv.Left, Tv.Top, 900, 700));
        Assert.False(AfterSettling(wrong with { IsMinimized = true }));
        Assert.False(AfterSettling(wrong, Layout(tvConnected: false)));
        Assert.False(_fill.ShouldFill(null, _layout, Ms(0)));
    }
}
