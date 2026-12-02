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
        Root.Children.Add(Kit.Card("Sound follows windows", null,
            Kit.Switch("Programs on the TV play on the TV", "Per program: a program plays on the TV only while all its visible windows are there. " +
                       "Your desk keeps its own sound.", s.FollowWindows, v => Set(x => x with { Sound = x.Sound with { FollowWindows = v } }))));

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
        var outCard = Kit.Card("Outputs", "Usually the TV's HDMI output is named after the TV.",
            Kit.Row("TV", Kit.Choices(tvChoices, s.TvDeviceId, id => Set(x => x with { Sound = x.Sound with { TvDeviceId = id } }), "TV sound output"),
                s.TvDeviceId.Length > 0 && outputs.All(o => o.Id != s.TvDeviceId) ? "The chosen output isn't connected right now." : null),
            Kit.Row("Desk", Kit.Choices(deskChoices, s.DeskDeviceId, id => Set(x => x with { Sound = x.Sound with { DeskDeviceId = id } }), "Desk sound output"),
                s.DeskDeviceId.Length > 0 && outputs.All(o => o.Id != s.DeskDeviceId) ? "The chosen output isn't connected right now." : null));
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
        Root.Children.Add(Kit.Card("Method", "Windows' own setting needs no extra program. The test routes only this app (silently) and puts it back.", method));

        static string? Exe(string t) => t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && t.IndexOfAny(['\\', '/', '"']) < 0 ? null : "Enter a program file name such as game.exe.";
        Root.Children.Add(Kit.Card("Programs to ignore", "Their windows never move sound (Windows' own parts).",
            Kit.ListEditor(s.IgnoredExes, l => Set(x => x with { Sound = x.Sound with { IgnoredExes = l } }), "Add a program, e.g. game.exe", check: Exe)));
        Root.Children.Add(Kit.Card("Reload after a switch", "Programs that only move their sound on a new stream: the active tab is reloaded (F5).",
            Kit.ListEditor(s.ReloadOnSwitchExes, l => Set(x => x with { Sound = x.Sound with { ReloadOnSwitchExes = l } }), "Add a program, e.g. firefox.exe", check: Exe)));
    }
}
