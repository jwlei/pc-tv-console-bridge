using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;

namespace PcTvConsoleBridge.Core.Tests;

public class TvControlTests
{
    private const string Dumpsys = """
          inputMap: inputId -> TvInputState
              inputId: com.vendor.tvinput/.TvPassThroughService/HW15
            15: Connection{ mHardwareInfo: TvInputHardwareInfo {id=15, type=9, hdmi_port=1} }
          mInputMap: com.vendor.tvinput/.TvPassThroughService/HW16 com.vendor.tvinput/.TvPassThroughService/HW15
        """;

    [Fact]
    public void Android_inputs_are_listed_and_the_pc_one_is_picked()
    {
        IReadOnlyList<string> ids = AndroidTvInputs.ParseInputIds(Dumpsys);
        Assert.Equal(["com.vendor.tvinput/.TvPassThroughService/HW15", "com.vendor.tvinput/.TvPassThroughService/HW16"], ids);
        Assert.Equal("com.vendor.tvinput/.TvPassThroughService/HW15", AndroidTvInputs.PickForPc(ids, "15"));
        Assert.Null(AndroidTvInputs.PickForPc(ids, "1"));
        Assert.Null(AndroidTvInputs.PickForPc(ids, ""));
    }

    [Fact]
    public void Hdmi_port_of_an_input_for_the_input_keys()
    {
        Assert.Equal(1, AndroidTvInputs.HdmiPort(Dumpsys, "com.vendor.tvinput/.TvPassThroughService/HW15"));
        Assert.Null(AndroidTvInputs.HdmiPort(Dumpsys, "com.vendor.tvinput/.TvPassThroughService/HW16"));
        Assert.Null(AndroidTvInputs.HdmiPort("id=7, type=9, hdmi_port=9", "a/.B/HW7"));   // only HDMI 1-4 have keys
        Assert.Equal("KEYCODE_TV_INPUT_HDMI_3", AndroidTvInputs.HdmiKey(3));
    }

    [Fact]
    public void Passthrough_link_is_fully_encoded_and_unsafe_ids_are_refused()
    {
        Assert.Equal("content://android.media.tv/passthrough/com.vendor.tvinput%2F.TvPassThroughService%2FHW15",
            AndroidTvInputs.PassthroughUri("com.vendor.tvinput/.TvPassThroughService/HW15"));
        Assert.Contains("%24", AndroidTvInputs.PassthroughUri("com.a/.B$C/HW1"), StringComparison.Ordinal);
        Assert.False(AndroidTvInputs.IsSafeInputId("x; reboot"));
        Assert.False(AndroidTvInputs.IsSafeInputId("a'b"));
        Assert.Throws<ArgumentException>(() => AndroidTvInputs.PassthroughUri("a b"));
    }

    [Fact]
    public void Mac_addresses_and_the_magic_packet()
    {
        byte[] mac = MacAddress.Parse("aa-bb-cc-dd-ee-0f")!;
        Assert.Equal("AA:BB:CC:DD:EE:0F", MacAddress.Format(mac));
        Assert.Null(MacAddress.Parse("00:00:00:00:00:00"));
        Assert.Null(MacAddress.Parse("AA:BB:CC"));
        Assert.Null(MacAddress.Parse("GG:BB:CC:DD:EE:FF"));
        byte[] packet = MacAddress.MagicPacket(mac);
        Assert.Equal(102, packet.Length);
        Assert.All(packet[..6], b => Assert.Equal(0xFF, b));
        Assert.Equal(mac, packet[96..102]);
    }

    [Theory]
    [InlineData("tvinput.hdmi2", "PowerOn", "tvinput.hdmi2", PcInput.Shown)]
    [InlineData("tvinput.hdmi1", "PowerOn", "tvinput.hdmi2", PcInput.NotShown)]
    [InlineData("tvinput.hdmi2", "DisplayOff", "tvinput.hdmi2", PcInput.NotShown)]
    [InlineData("tvinput.hdmi3", "PowerOn", "", PcInput.Shown)]
    [InlineData("12", "PowerOn", "", PcInput.NotShown)]
    public void Roku_answers(string app, string power, string pcInput, PcInput expected)
    {
        string appXml = $"""<?xml version="1.0" encoding="UTF-8" ?><active-app><app id="{app}" type="tvin" version="1.0">HDMI</app></active-app>""";
        string powerXml = $"<device-info><power-mode>{power}</power-mode></device-info>";
        Assert.Equal(expected, RokuEcp.Parse(appXml, powerXml, pcInput));
        Assert.Equal(PcInput.Unknown, RokuEcp.Parse("not xml", "<device-info><power-mode>PowerOn</power-mode></device-info>", pcInput));
        Assert.Null(RokuEcp.ActiveApp("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/x\">]><active-app><app id=\"&e;\"/></active-app>"));
    }

    [Fact]
    public void Lg_messages_and_answers()
    {
        Assert.Contains("\"client-key\":\"k1\"", LgSsap.Register("k1"), StringComparison.Ordinal);
        Assert.DoesNotContain("client-key", LgSsap.Register(""), StringComparison.Ordinal);
        Assert.Contains("ssap://system.launcher/launch", LgSsap.Launch("com.webos.app.hdmi1"), StringComparison.Ordinal);
        var msg = LgSsap.Read("""{"type":"registered","id":"register_0","payload":{"client-key":"abc"}}""");
        Assert.Equal("registered", msg!.Value.Type);
        Assert.Equal("abc", (string?)msg.Value.Payload!["client-key"]);
        Assert.Null(LgSsap.Read("nope"));
        Assert.Equal(PcInput.Shown, LgSsap.Parse("com.webos.app.hdmi2", "com.webos.app.hdmi2"));
        Assert.Equal(PcInput.NotShown, LgSsap.Parse("netflix", "com.webos.app.hdmi2"));
        Assert.Equal(PcInput.Unknown, LgSsap.Parse(null, ""));
    }

    [Theory]
    [InlineData("opening a connection to the CEC adapter...\npower status: on\n", true)]
    [InlineData("power status: standby", false)]
    [InlineData("power status: unknown", null)]
    [InlineData("ERROR: no adapter found", null)]
    public void Cec_power(string output, bool? expected) => Assert.Equal(expected, CecOutput.TvPower(output));

    [Fact]
    public void Xbox_button_wakes_the_tv_only_when_it_isnt_showing_the_pc()
    {
        var a = new TriggerActions { TvMode = TvModeAction.TurnOn, Home = HomeAction.Open, WakeTv = true };
        var off = new ActionContext(TvModeOn: false, TvAnswers: false, ControllerConnected: true, GameRunning: false, GameOnTv: false, HomeConfigured: true);
        ActionPlan wake = ActionPlanner.Plan(ActionTrigger.XboxButton, a, off);
        Assert.True(wake.WakeTv);
        Assert.Null(wake.SetTvMode);
        Assert.False(wake.OpenHome);

        ActionPlan normal = ActionPlanner.Plan(ActionTrigger.XboxButton, a, off with { TvAnswers = true, TvShowsPc = true });
        Assert.False(normal.WakeTv);
        Assert.True(normal.OpenHome);

        // TV on another input while TV mode is still on (it turns off after a delay): the input decides.
        var otherInput = off with { TvModeOn = true, TvAnswers = true, TvInputKnown = true };
        Assert.True(ActionPlanner.Plan(ActionTrigger.XboxButton, a, otherInput).WakeTv);
        // Without knowing the input (ping only), TV mode on means the TV is in use: no wake.
        Assert.False(ActionPlanner.Plan(ActionTrigger.XboxButton, a, otherInput with { TvInputKnown = false }).WakeTv);

        Assert.False(TriggerChoices.IsValid(ActionTrigger.TvLeftPc, new TriggerActions { TvMode = TvModeAction.TurnOff, WakeTv = true }));
        Assert.True(new ActionSettings { XboxButtonHeld = new TriggerActions { WakeTv = true } }.UsesHold);
    }

    [Fact]
    public void New_detection_settings_are_checked()
    {
        var tv = new TvSettings { Detection = TvDetection.Cec };
        Assert.Contains(SettingsValidator.Validate(new AppSettings { Tv = tv }), e => e.Contains("cec-client", StringComparison.Ordinal));
        Assert.Empty(SettingsValidator.Validate(new AppSettings { Tv = tv with { CecClientPath = @"C:\libCEC\cec-client.exe" } }));
        Assert.NotEmpty(SettingsValidator.Validate(new AppSettings { Tv = new TvSettings { MacAddress = "nope" } }));
        Assert.NotEmpty(SettingsValidator.Validate(new AppSettings { Tv = new TvSettings { Detection = TvDetection.Roku, Host = "tv", PcInputId = "a;b" } }));
    }

    [Fact]
    public void Problems_with_behaviour_settings_show_on_the_behaviour_page()
    {
        // The page shows the problems that start with its prefix: these settings are edited in Settings → Behaviour.
        var tv = new TvSettings { MacAddress = "nope", AdbSwitchInputId = "a;b", DeskScreensOff = true, DisconnectOutsideTvMode = true, Detection = TvDetection.Manual };
        IReadOnlyList<string> problems = SettingsValidator.Validate(new AppSettings { Tv = tv });
        Assert.Equal(4, problems.Count(e => e.StartsWith("Behaviour:", StringComparison.Ordinal)));
        Assert.Contains(SettingsValidator.Validate(new AppSettings { Games = new GameSettings { FullResolution = (FullResolutionMode)99 } }),
            e => e.StartsWith("Behaviour:", StringComparison.Ordinal));
    }
}
