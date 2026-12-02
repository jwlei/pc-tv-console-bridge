using PcTvConsoleBridge.Core.Input;
using PcTvConsoleBridge.Core.Tv;

namespace PcTvConsoleBridge.Core.Tests;

public class AdbTvOutputTests
{
    private const string Setting = "vendor_tv_input_current";

    // Shaped like real answers: the input viewer in front on the PC input, a launcher on the home screen
    // (the input setting keeps the last input even on the home screen — so both signals are needed).
    private const string OnPc = """
          topResumedActivity=ActivityRecord{5af2a86 u0 com.example.launcher/.ui.input.InternalTvActivity t531}
        15
        """;
    private const string OnHome = """
          topResumedActivity=ActivityRecord{1aec944 u0 com.example.launcher/.ui.home.MainActivity t524}
        15
        """;
    private const string OnOtherInput = """
          topResumedActivity=ActivityRecord{5af2a86 u0 com.example.launcher/.ui.input.InternalTvActivity t531}
        16
        """;

    [Fact]
    public void Pc_input_in_front_is_shown()
    {
        Assert.Equal(PcInput.Shown, AdbTvOutput.Parse(OnPc, Setting, "15"));
    }

    [Fact]
    public void Home_screen_is_not_shown_even_though_the_input_setting_still_says_pc()
    {
        Assert.Equal(PcInput.NotShown, AdbTvOutput.Parse(OnHome, Setting, "15"));
    }

    [Fact]
    public void Another_hdmi_input_is_not_shown()
    {
        Assert.Equal(PcInput.NotShown, AdbTvOutput.Parse(OnOtherInput, Setting, "15"));
    }

    [Fact]
    public void Input_id_must_match_the_whole_line()
    {
        Assert.Equal(PcInput.NotShown, AdbTvOutput.Parse(OnPc.Replace("15", "150", StringComparison.Ordinal), Setting, "15"));
    }

    [Fact]
    public void Without_an_input_setting_any_input_viewer_counts()
    {
        Assert.Equal(PcInput.Shown, AdbTvOutput.Parse(OnOtherInput, null, null));
        Assert.Equal(PcInput.NotShown, AdbTvOutput.Parse(OnHome, null, null));
    }

    [Theory]
    [InlineData("error: device '192.0.2.1:5555' not found")]
    [InlineData("error: device unauthorized.")]
    [InlineData("error: device offline")]
    [InlineData("adb: no devices/emulators found")]
    [InlineData("")]
    public void Connection_problems_are_unknown(string output)
    {
        Assert.Equal(PcInput.Unknown, AdbTvOutput.Parse(output, Setting, "15"));
    }

    [Fact]
    public void Shell_command_includes_the_setting_only_when_safe()
    {
        Assert.Equal("dumpsys activity activities | grep -m1 topResumedActivity", AdbTvOutput.ShellCommand(null));
        Assert.EndsWith("; settings get secure " + Setting, AdbTvOutput.ShellCommand(Setting), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => AdbTvOutput.ShellCommand("x; reboot"));
        Assert.False(AdbTvOutput.IsSafeSettingName("a b"));
        Assert.False(AdbTvOutput.IsSafeSettingName("$(id)"));
    }

    [Fact]
    public void Special_characters_in_the_pc_input_id_are_matched_literally()
    {
        Assert.Equal(PcInput.NotShown, AdbTvOutput.Parse(OnPc, Setting, "1."));
    }
}

public class HotkeyTests
{
    [Theory]
    [InlineData("Alt+Shift+Oem102", HotkeyModifiers.Alt | HotkeyModifiers.Shift, 0xE2)]
    [InlineData("Alt+Shift+Z", HotkeyModifiers.Alt | HotkeyModifiers.Shift, 'Z')]
    [InlineData("ctrl + alt + t", HotkeyModifiers.Control | HotkeyModifiers.Alt, 'T')]
    [InlineData("Win+F12", HotkeyModifiers.Win, 0x7B)]
    [InlineData("Alt+1", HotkeyModifiers.Alt, '1')]
    public void Parses(string text, HotkeyModifiers mods, int vk)
    {
        Hotkey h = Hotkey.Parse(text)!;
        Assert.Equal(mods, h.Modifiers);
        Assert.Equal(vk, h.VirtualKey);
    }

    [Fact]
    public void Display_shows_the_less_than_key()
    {
        Assert.Equal("Alt+Shift+<", Hotkey.Parse("Alt+Shift+Oem102")!.Display);
    }

    [Theory]
    [InlineData("Z")]                // no modifier would block typing
    [InlineData("Alt+")]
    [InlineData("Alt+Alt+Z")]
    [InlineData("Hyper+Z")]
    [InlineData("Alt+F25")]
    [InlineData("Alt+NoSuchKey")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejects(string? text)
    {
        Assert.Null(Hotkey.Parse(text));
    }
}
