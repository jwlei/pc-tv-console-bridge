using PcTvConsoleBridge.Core.Sound;
using PcTvConsoleBridge.Core.Windows;
using static PcTvConsoleBridge.Core.Tests.TestScreens;

namespace PcTvConsoleBridge.Core.Tests;

public class SoundPlannerTests
{
    private const string Browser = @"C:\Program Files\Mozilla Firefox\firefox.exe";
    private static readonly HashSet<string> None = [];
    private static readonly HashSet<string> Ignored = new(SoundPlanner.DefaultIgnoredExes, StringComparer.OrdinalIgnoreCase);

    private static SoundPlan Plan(IEnumerable<WindowInfo> windows, HashSet<string>? routed = null) =>
        SoundPlanner.Plan(windows, Layout(), routed ?? None, Ignored);

    [Fact]
    public void All_windows_on_the_tv_moves_sound_to_the_tv()
    {
        SoundPlan p = Plan([GameOnTv()]);
        Assert.Equal(["foo.exe"], p.ToTv);
        Assert.Empty(p.ToDesk);
    }

    [Fact]
    public void One_window_at_the_desk_keeps_sound_at_the_desk()
    {
        Assert.True(Plan([AppOnTv(Browser, handle: 1), AppOnDesk(Browser, handle: 2)]).IsEmpty);
    }

    [Fact]
    public void Routed_program_with_a_window_back_at_the_desk_moves_back()
    {
        SoundPlan p = Plan([AppOnDesk(Browser)], routed: ["firefox.exe"]);
        Assert.Equal(["firefox.exe"], p.ToDesk);
    }

    [Fact]
    public void Already_routed_program_is_not_routed_again()
    {
        Assert.True(Plan([GameOnTv()], routed: ["foo.exe"]).IsEmpty);
    }

    [Fact]
    public void Minimising_or_closing_does_not_move_sound()
    {
        Assert.True(Plan([GameOnTv() with { IsMinimized = true }]).IsEmpty);
        Assert.True(Plan([], routed: ["foo.exe"]).IsEmpty);                          // closed: keeps its device
        Assert.True(Plan([AppOnDesk(Browser) with { IsMinimized = true }], routed: ["firefox.exe"]).IsEmpty);
    }

    [Fact]
    public void Shell_windows_dialogs_and_cloaked_windows_are_ignored()
    {
        Assert.True(Plan([AppOnTv(@"C:\Windows\explorer.exe")]).IsEmpty);
        Assert.True(Plan([GameOnTv() with { HasOwner = true }]).IsEmpty);
        Assert.True(Plan([GameOnTv() with { IsCloaked = true }]).IsEmpty);
    }

    [Fact]
    public void Sound_check_moved_waiting_stayed_and_silent()
    {
        const string tv = "{tv}", desk = "{desk}";
        TimeSpan early = TimeSpan.FromSeconds(1), late = SoundCheck.Grace;
        Assert.Equal(SoundCheckResult.Moved, SoundCheck.Evaluate(tv, [desk, tv], early).Result);
        Assert.Equal(SoundCheckResult.Moved, SoundCheck.Evaluate(tv, ["{TV}"], late).Result);   // IDs ignore case
        Assert.Equal(SoundCheckResult.Waiting, SoundCheck.Evaluate(tv, [desk], early).Result);
        Assert.Equal((SoundCheckResult.StayedElsewhere, desk), SoundCheck.Evaluate(tv, [desk], late));
        Assert.Equal(SoundCheckResult.NoSound, SoundCheck.Evaluate(tv, [], late).Result);
    }

    [Fact]
    public void Browsers_are_checked_sooner_and_only_reloaded_when_sound_really_stayed_behind()
    {
        const string tv = "{tv}", desk = "{desk}";
        TimeSpan after = Browsers.CheckAfter;
        Assert.Equal((SoundCheckResult.StayedElsewhere, desk), SoundCheck.Evaluate(tv, [desk], after, after));   // reload
        Assert.Equal(SoundCheckResult.NoSound, SoundCheck.Evaluate(tv, [], after, after).Result);   // nothing playing: no reload
        Assert.Equal(SoundCheckResult.Moved, SoundCheck.Evaluate(tv, [tv], after, after).Result);   // followed by itself
        Assert.Contains("firefox.exe", Browsers.Known);
        Assert.Contains("chrome.exe", Browsers.Known);
        Assert.Contains("msedge.exe", Browsers.Known);
    }

    [Fact]
    public void Nothing_goes_to_the_tv_without_a_tv()
    {
        SoundPlan p = SoundPlanner.Plan([GameOnTv()], Layout(tvConnected: false), None, Ignored);
        Assert.Empty(p.ToTv);
    }
}
