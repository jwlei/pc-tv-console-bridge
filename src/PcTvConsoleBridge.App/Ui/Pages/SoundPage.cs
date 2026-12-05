using System.Windows;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Audio;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → Sound: whether sound follows windows, the TV and desk outputs, the method, and program lists.</summary>
internal sealed class SoundPage(SettingsDraft draft) : SettingsPageBase(draft)
{
    private string _testResult = "";

    protected override void Build()
    {
        SoundSettings s = S.Sound;
        Root.Children.Add(Kit.Card("Sound", null,
            Kit.Switch("Sound follows windows", "A program plays on the TV while all its windows are on the TV. Everything else keeps " +
                       "playing at your desk.", s.FollowWindows, v => Set(x => x with { Sound = x.Sound with { FollowWindows = v } }))));

        IReadOnlyList<AudioDevice> outputs;
        try
        {
            outputs = AudioDevices.ListOutputs();
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            outputs = [];
        }
        var tvChoices = outputs.Select(o => (o.Id, o.Name, true)).ToList();
        var deskChoices = new List<(string, string, bool)> { ("", "Windows' default output", true) };
        deskChoices.AddRange(outputs.Select(o => (o.Id, o.Name, true)));
        var outCard = Kit.Card("Outputs", null,
            Kit.Row("TV", Kit.Dropdown(tvChoices, s.TvDeviceId, id => Set(x => x with { Sound = x.Sound with { TvDeviceId = id } }), "TV sound output", 420),
                s.TvDeviceId.Length > 0 && outputs.All(o => o.Id != s.TvDeviceId) ? "The chosen output isn't connected right now." : "Usually named after the TV (HDMI)."),
            Kit.Row("Desk", Kit.Dropdown(deskChoices, s.DeskDeviceId, id => Set(x => x with { Sound = x.Sound with { DeskDeviceId = id } }), "Desk sound output", 420),
                s.DeskDeviceId.Length > 0 && outputs.All(o => o.Id != s.DeskDeviceId) ? "The chosen output isn't connected right now." : "Where sound goes back to."));
        Root.Children.Add(outCard);

        var method = new System.Windows.Controls.StackPanel();
        method.Children.Add(Kit.Choices(
            [(AudioBackend.Native, "Windows' own per-app setting", true), (AudioBackend.Svcl, "NirSoft svcl", true)],
            s.Backend, b => Set(x => x with { Sound = x.Sound with { Backend = b } }), "Method"));
        if (s.Backend == AudioBackend.Svcl)
        {
            var svcl = Kit.Field(s.SvclPath, v => Type(x => x with { Sound = x.Sound with { SvclPath = v } }), "svcl.exe");
            method.Children.Add(Kit.Row("svcl.exe", UiKit.FieldWithButtons(svcl, Kit.SmallButton("Browse…", () =>
            {
                if (UiKit.PickExe("Choose svcl.exe", s.SvclPath) is string p)
                {
                    Set(x => x with { Sound = x.Sound with { SvclPath = p } });
                }
            }))));
        }
        var result = Kit.Body(_testResult);
        var test = Kit.SmallButton("Test", () =>
        {
            _testResult = SelfTest.SoundTestLine(S.Sound.TvDeviceId);
            result.Text = _testResult;
        });
        test.HorizontalAlignment = HorizontalAlignment.Left;
        test.Margin = new Thickness(0, 8, 0, 0);
        method.Children.Add(test);
        method.Children.Add(result);
        Root.Children.Add(Kit.Card("Method", "Windows' own per-app setting needs nothing extra. Test moves only PlayBridge's own (silent) " +
                                             "sound to the TV and back.", method));

        static string? Exe(string t) => t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && t.IndexOfAny(['\\', '/', '"']) < 0 ? null : "Enter a program file name such as game.exe.";
        Root.Children.Add(Kit.Card("Sound never moves for", "Windows' own parts are listed here. Single programs can also be set in Settings → Games.",
            Kit.ListEditor(s.IgnoredExes, l => Set(x => x with { Sound = x.Sound with { IgnoredExes = l } }), "Add a program, e.g. game.exe", check: Exe)));
        Root.Children.Add(Kit.Card("Browsers", "Browsers keep sound that is already playing on its old output; new sound follows. " +
                                               "After a move PlayBridge checks where they really play.",
            Kit.Switch("Reload the tab when its sound stays behind", "Presses F5 in the browser, only when it is in front and its " +
                       "sound really stayed on the old output. Off: you get a notification instead.",
                s.ReloadBrowserTabs, v => Set(x => x with { Sound = x.Sound with { ReloadBrowserTabs = v } })),
            Kit.Group("Browsers and other programs that work this way"),
            Kit.ListEditor(s.ReloadOnSwitchExes, l => Set(x => x with { Sound = x.Sound with { ReloadOnSwitchExes = l } }), "Add a program, e.g. firefox.exe", check: Exe)));
    }
}
