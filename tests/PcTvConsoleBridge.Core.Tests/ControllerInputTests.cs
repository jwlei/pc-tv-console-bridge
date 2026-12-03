using PcTvConsoleBridge.Core.Input;

namespace PcTvConsoleBridge.Core.Tests;

/// <summary>Whose console button counts (player 1 or anyone), and the Switch Pro Controller's reports.</summary>
public class ControllerInputTests
{
    private static readonly XInputSlot Empty = new(false, false);
    private static readonly XInputSlot Idle = new(true, false);
    private static readonly XInputSlot Pressed = new(true, true);

    [Fact]
    public void Only_player_one_counts_by_default()
    {
        Assert.Equal(new GuideReading(true, 0), GuideSources.Read([Pressed, Idle, Empty, Empty], [], anyController: false));
        Assert.False(GuideSources.Read([Idle, Pressed, Empty, Empty], [], anyController: false).Down);
    }

    [Fact]
    public void Player_one_is_the_first_connected_slot()
    {
        // The first controller was switched off: the next connected one is player 1.
        Assert.Equal(new GuideReading(true, 1), GuideSources.Read([Empty, Pressed, Idle, Empty], [], anyController: false));
    }

    [Fact]
    public void With_an_xbox_style_controller_connected_other_controllers_are_not_player_one()
    {
        // DS4Windows: the PlayStation pad is also seen as an Xbox pad; its directly read PS button doesn't count twice.
        Assert.False(GuideSources.Read([Idle, Empty, Empty, Empty], [true], anyController: false).Down);
    }

    [Fact]
    public void Without_xbox_style_controllers_the_first_other_controller_is_player_one()
    {
        Assert.Equal(new GuideReading(true, null), GuideSources.Read([Empty, Empty, Empty, Empty], [true, false], anyController: false));
        Assert.False(GuideSources.Read([Empty, Empty, Empty, Empty], [false, true], anyController: false).Down);
        Assert.False(GuideSources.Read([Empty, Empty, Empty, Empty], [], anyController: false).Down);
    }

    [Fact]
    public void With_every_controller_allowed_any_button_counts()
    {
        Assert.Equal(new GuideReading(true, 2), GuideSources.Read([Idle, Empty, Pressed, Empty], [], anyController: true));
        Assert.Equal(new GuideReading(true, null), GuideSources.Read([Idle, Empty, Empty, Empty], [false, true], anyController: true));
        Assert.False(GuideSources.Read([Idle, Idle, Empty, Empty], [false], anyController: true).Down);
    }

    [Fact]
    public void Empty_slots_never_count_even_with_stale_buttons()
    {
        Assert.False(GuideSources.Read([new XInputSlot(false, true), Empty, Empty, Empty], [], anyController: true).Down);
    }

    // ---------- Switch Pro Controller ----------

    private const ushort Nintendo = 0x057E, ProController = 0x2009;

    [Fact]
    public void Only_the_pro_controller_is_read()
    {
        Assert.True(NintendoReports.IsSupported(Nintendo, ProController));
        Assert.False(NintendoReports.IsSupported(Nintendo, 0x2006));   // a single Joy-Con
        Assert.True(HidPadReports.IsSupported(Nintendo, ProController));
        Assert.True(HidPadReports.IsSupported(PlayStationReports.SonyVendorId, 0x0CE6));
        Assert.Equal("Switch Pro Controller", HidPadReports.Model(Nintendo, ProController));
    }

    [Fact]
    public void Home_is_found_in_the_basic_bluetooth_report()
    {
        byte[] report = [0x3F, 0x00, 0x10, 0x08, 0, 0x80, 0, 0x80, 0, 0x80, 0, 0x80];
        Assert.True(NintendoReports.IsHomeDown(report));
        report[2] = 0x20;   // Capture only
        Assert.False(NintendoReports.IsHomeDown(report));
    }

    [Theory]
    [InlineData(0x30)]
    [InlineData(0x21)]
    public void Home_is_found_in_the_full_report(byte id)
    {
        var report = new byte[49];
        report[0] = id;
        report[4] = 0x10;
        Assert.True(NintendoReports.IsHomeDown(report));
        report[4] = 0x02;   // Plus only
        Assert.False(NintendoReports.IsHomeDown(report));
        Assert.True(HidPadReports.IsConsoleButtonDown(Nintendo, ProController, [id, 0, 0, 0, 0x10, 0]));
    }

    [Fact]
    public void Unknown_and_short_reports_are_ignored()
    {
        Assert.Null(NintendoReports.IsHomeDown([0x81, 0x01, 0x00, 0x03]));
        Assert.Null(NintendoReports.IsHomeDown([0x30, 0, 0]));
        Assert.Null(NintendoReports.IsHomeDown([]));
        Assert.Equal(NavButtons.None, NintendoReports.Nav([0x3F]));
    }

    [Fact]
    public void Basic_report_navigation_uses_nintendos_layout()
    {
        Assert.Equal(NavButtons.Confirm, NintendoReports.Nav([0x3F, 0x02, 0x00, 0x08]));   // A (right face button)
        Assert.Equal(NavButtons.Back, NintendoReports.Nav([0x3F, 0x01, 0x00, 0x08]));      // B (bottom face button)
        Assert.Equal(NavButtons.Up | NavButtons.Right, NintendoReports.Nav([0x3F, 0x00, 0x00, 0x01]));
        Assert.Equal(NavButtons.None, NintendoReports.Nav([0x3F, 0x00, 0x00, 0x08]));     // D-pad centred
    }

    [Fact]
    public void Full_report_navigation_uses_nintendos_layout()
    {
        Assert.Equal(NavButtons.Confirm, NintendoReports.Nav([0x30, 0, 0, 0x08, 0, 0]));
        Assert.Equal(NavButtons.Back, NintendoReports.Nav([0x30, 0, 0, 0x04, 0, 0]));
        Assert.Equal(NavButtons.Down | NavButtons.Left, NintendoReports.Nav([0x30, 0, 0, 0, 0, 0x09]));
    }
}
