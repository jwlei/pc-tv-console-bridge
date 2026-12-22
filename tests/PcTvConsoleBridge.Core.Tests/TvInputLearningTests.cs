using PcTvConsoleBridge.Core.Tv;

namespace PcTvConsoleBridge.Core.Tests;

public class TvInputLearningTests
{
    // Shaped like real TVs: the input viewer while an HDMI input is shown, a launcher on the home screen, and a
    // vendor setting holding the current input (which keeps the last input on the home screen).
    private const string FrontInput = "  topResumedActivity=ActivityRecord{5af2a86 u0 com.example.launcher/.ui.input.InternalTvActivity t531}";
    private const string FrontHome = "  topResumedActivity=ActivityRecord{1aec944 u0 com.example.launcher/.ui.home.MainActivity t524}";
    private const string FrontUnknownViewer = "  topResumedActivity=ActivityRecord{77 u0 com.vendor.hdmi/.PassthroughScreen t9}";

    private const string SettingsPc = """
        accessibility_enabled=0
        vendor_tv_input_current_device_id=15
        screensaver_last_time=1764671234
        android_id=abcdef0123456789
        """;
    private const string SettingsHdmi2 = """
        accessibility_enabled=0
        vendor_tv_input_current_device_id=16
        screensaver_last_time=1764679999
        android_id=abcdef0123456789
        """;

    [Fact]
    public void Another_hdmi_input_gives_an_exact_rule()
    {
        LearnedInput r = TvInputLearning.Learn(FrontInput, SettingsPc, FrontInput, SettingsHdmi2);
        Assert.Equal(LearnQuality.Exact, r.Quality);
        Assert.Equal("vendor_tv_input_current_device_id", r.InputSetting);
        Assert.Equal("15", r.PcInputId);
        Assert.Null(r.ViewerActivity);   // the built-in list already knows InternalTvActivity
    }

    [Fact]
    public void Changing_timestamps_are_never_taken_for_the_input()
    {
        LearnedInput r = TvInputLearning.Learn(FrontInput, SettingsPc, FrontInput, SettingsHdmi2);
        Assert.NotEqual("screensaver_last_time", r.InputSetting);
    }

    [Fact]
    public void Home_screen_as_second_step_tells_inputs_from_apps_only()
    {
        // The input setting doesn't change on the home screen; only the app in front does.
        LearnedInput r = TvInputLearning.Learn(FrontInput, SettingsPc, FrontHome, SettingsPc);
        Assert.Equal(LearnQuality.AnyInput, r.Quality);
        Assert.Null(r.InputSetting);
        Assert.Contains("another HDMI input", r.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_input_viewer_is_learned()
    {
        LearnedInput r = TvInputLearning.Learn(FrontUnknownViewer, SettingsPc, FrontHome, SettingsHdmi2);
        Assert.Equal("com.vendor.hdmi/.PassthroughScreen", r.ViewerActivity);
        Assert.Equal(LearnQuality.Exact, r.Quality);
        Assert.Equal(PcInput.Shown, AdbTvOutput.Parse(FrontUnknownViewer + "\n15", r.InputSetting, r.PcInputId, r.ViewerActivity));
        Assert.Equal(PcInput.NotShown, AdbTvOutput.Parse(FrontUnknownViewer + "\n15", r.InputSetting, r.PcInputId));
    }

    [Fact]
    public void Nothing_changed_fails_with_a_hint()
    {
        LearnedInput r = TvInputLearning.Learn(FrontHome, SettingsPc, FrontHome, SettingsPc);
        Assert.Equal(LearnQuality.Failed, r.Quality);
    }

    [Fact]
    public void Without_the_app_in_front_nothing_is_learned()
    {
        // The setting alone would be saved as "found" and then never recognise the PC.
        LearnedInput r = TvInputLearning.Learn("", SettingsPc, FrontHome, SettingsHdmi2);
        Assert.Equal(LearnQuality.Failed, r.Quality);
        Assert.Null(r.InputSetting);
    }

    [Theory]
    [InlineData("    mResumedActivity: ActivityRecord{77 u0 com.vendor.hdmi/.PassthroughScreen t9}\n  mWakefulness=Awake", "com.vendor.hdmi/.PassthroughScreen")]
    [InlineData("", null)]
    [InlineData("no activity here", null)]
    [InlineData(FrontHome, "com.example.launcher/.ui.home.MainActivity")]
    public void Front_activity(string text, string? expected)
    {
        Assert.Equal(expected, TvInputLearning.FrontActivity(text));
    }

    [Fact]
    public void Settings_parse_ignores_noise()
    {
        IReadOnlyDictionary<string, string> s = TvInputLearning.ParseSettings("a=1\r\n\r\nnot a setting\nb=x=y\n");
        Assert.Equal("1", s["a"]);
        Assert.Equal("x=y", s["b"]);
        Assert.Equal(2, s.Count);
    }
}
