using System.Windows;
using System.Windows.Controls;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Tv;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → TV: which screen is the TV, which is the main desk screen, and how the app finds out that the
/// TV shows the PC (Android TV over ADB, ping only, or manual), with "Learn PC input" and "Test now".</summary>
internal sealed class TvPage(SettingsDraft draft) : SettingsPageBase(draft)
{
    private string _testResult = "";

    protected override void Build()
    {
        ScreenSnapshot screens = ScreenReader.Read();
        TvSettings tv = S.Tv;

        // TV screen
        var tvChoices = screens.Screens.Select(s => (s.Screen.HardwareId, ScreenLabel(s), true)).ToList();
        UIElement tvScreen = tvChoices.Count == 0
            ? Kit.Muted("No screens found.")
            : Kit.Choices(tvChoices, tv.ScreenId, id => Set(x => x with { Tv = x.Tv with { ScreenId = id } }), "TV screen");
        var identify = Kit.SmallButton("Identify screens", () => IdentifyWindow.ShowAll(screens));
        identify.HorizontalAlignment = HorizontalAlignment.Left;
        identify.Margin = new Thickness(0, 6, 0, 0);
        var tvCard = Kit.Card("TV screen", "Which screen is the TV. Screens are recognised by their hardware ID, so this stays right when Windows renumbers them.",
            tvScreen, identify);
        if (tv.ScreenId.Length > 0 && screens.IndexOf(tv.ScreenId) < 0)
        {
            ((StackPanel)tvCard.Child).Children.Add(Kit.Muted($"{tv.ScreenId} isn't connected right now (the TV may be off)."));
        }
        Root.Children.Add(tvCard);

        // Desk screen
        var deskChoices = new List<(string, string, bool)> { ("", "Windows' main display", true) };
        deskChoices.AddRange(screens.Screens.Where(s => !s.Screen.HardwareId.Equals(tv.ScreenId, StringComparison.OrdinalIgnoreCase))
            .Select(s => (s.Screen.HardwareId, ScreenLabel(s), true)));
        Root.Children.Add(Kit.Card("Main desk screen", "Where windows go back to when they leave the TV (unless they remember a spot).",
            Kit.Choices(deskChoices, S.Desk.MainScreenId, id => Set(x => x with { Desk = x.Desk with { MainScreenId = id } }), "Main desk screen")));

        // Detection
        var detection = new StackPanel();
        detection.Children.Add(Kit.Choices(
            [(TvDetection.AndroidTvAdb, "Android / Google TV (ADB)", true), (TvDetection.PingOnly, "Ping only", true), (TvDetection.Manual, "Manual", true)],
            tv.Detection, d => Set(x => x with { Tv = x.Tv with { Detection = d } }), "Detection"));
        detection.Children.Add(Kit.Muted(tv.Detection switch
        {
            TvDetection.AndroidTvAdb => "Best: the TV says over the network which input it shows. Needs network debugging on the TV " +
                                        "(Settings → System → Developer options) and adb.exe (Android platform-tools).",
            TvDetection.PingOnly => "For TVs without ADB: the TV answering on the network counts as \"showing the PC\" (it can't see inputs).",
            _ => "The app never switches by itself: use the hotkey, the tray menu or the Xbox button.",
        }, 11, new Thickness(0, 0, 0, 4)));
        if (tv.Detection != TvDetection.Manual)
        {
            detection.Children.Add(Kit.Row("TV name or address",
                Kit.Field(tv.Host, v => Type(x => x with { Tv = x.Tv with { Host = v } }), "TV name or address"),
                "Its network name (e.g. living-room-tv) or IP address. A fixed address (DHCP reservation) is most reliable."));
            detection.Children.Add(Kit.Row("Fallback address",
                Kit.Field(tv.FallbackIp, v => Type(x => x with { Tv = x.Tv with { FallbackIp = v } }), "Fallback address"),
                "Optional: used when the name can't be found."));
        }
        if (tv.Detection == TvDetection.AndroidTvAdb)
        {
            TextBox adb = Kit.Field(tv.AdbPath, v => Type(x => x with { Tv = x.Tv with { AdbPath = v } }), "adb.exe");
            detection.Children.Add(Kit.Row("adb.exe", UiKit.FieldWithButtons(adb,
                Kit.SmallButton("Find", () =>
                {
                    if (AdbTools.FindAdb() is string found)
                    {
                        Set(x => x with { Tv = x.Tv with { AdbPath = found } });
                    }
                    else
                    {
                        MessageBox.Show(Window.GetWindow(this), "adb.exe wasn't found. Download Android platform-tools, unzip them, then use Browse.",
                            "PC-TV Console Bridge");
                    }
                }),
                Kit.SmallButton("Browse…", () =>
                {
                    if (UiKit.PickExe("Choose adb.exe", tv.AdbPath) is string picked)
                    {
                        Set(x => x with { Tv = x.Tv with { AdbPath = picked } });
                    }
                }))));
            detection.Children.Add(Kit.Row("ADB port",
                Kit.Field(tv.AdbPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    v => Type(x => x with { Tv = x.Tv with { AdbPort = ParseInt(v, 0) } }), "ADB port", 100)));

            string learned = tv.AdbInputSetting.Length > 0
                ? $"\"{tv.AdbInputSetting}\" = {tv.PcInputId}" + (tv.AdbViewerActivity.Length > 0 ? $", viewer {tv.AdbViewerActivity}" : "")
                : tv.AdbViewerActivity.Length > 0 ? $"viewer {tv.AdbViewerActivity} (any input counts)" : "not learned yet: any input counts as the PC";
            var learnRow = new StackPanel();
            learnRow.Children.Add(Kit.Body(learned));
            var learn = Kit.SmallButton("Learn PC input…", () =>
            {
                LearnedInput? r = LearnInputWindow.Run(Window.GetWindow(this), S.Tv);
                if (r is not null && r.Quality != LearnQuality.Failed)
                {
                    Set(x => x with { Tv = x.Tv with { AdbInputSetting = r.InputSetting ?? "", PcInputId = r.PcInputId ?? "", AdbViewerActivity = r.ViewerActivity ?? "" } });
                }
            });
            learn.HorizontalAlignment = HorizontalAlignment.Left;
            learn.Margin = new Thickness(0, 6, 0, 0);
            learnRow.Children.Add(learn);
            detection.Children.Add(Kit.Row("PC input", learnRow, "Shows the TV which input is the PC, so other inputs don't count."));
            detection.Children.Add(Kit.Switch("Stop adb when the app exits",
                "adb keeps a small background service running (on this PC only, port 5037). Turn off if you use other Android tools " +
                "and want it kept; they start it again when needed anyway.",
                tv.StopAdbOnExit, v => Set(x => x with { Tv = x.Tv with { StopAdbOnExit = v } })));
        }
        if (tv.Detection != TvDetection.Manual)
        {
            detection.Children.Add(Kit.Row("TV mode off after",
                Kit.Field(tv.OffDelaySeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    v => Type(x => x with { Tv = x.Tv with { OffDelaySeconds = ParseInt(v, -1) } }), "Seconds before TV mode turns off", 100),
                "Seconds the TV must be away from the PC (or off) first."));
            var resultText = Kit.Body(_testResult);
            var test = Kit.SmallButton("Test now", async () =>
            {
                resultText.Text = "Asking the TV…";
                _testResult = await TestAsync(S.Tv);
                resultText.Text = _testResult;
            });
            test.HorizontalAlignment = HorizontalAlignment.Left;
            test.Margin = new Thickness(0, 10, 0, 0);
            detection.Children.Add(test);
            detection.Children.Add(resultText);
        }
        Root.Children.Add(Kit.Card("How the app knows the TV shows the PC", null, detection));

        var display = new StackPanel();
        display.Children.Add(Kit.Switch("Make the TV the main display",
            "Games that always open on the main display (many older and Unity games) start on the TV. The taskbar and " +
            "desktop icons move to the TV meanwhile.",
            tv.TvMainDisplay, v => Set(x => x with { Tv = x.Tv with { TvMainDisplay = v } })));
        display.Children.Add(Kit.Switch("Turn the desk screens off",
            tv.Detection == TvDetection.Manual
                ? "Needs automatic detection (above), so the screens come back when the TV leaves the PC."
                : "Only the TV stays on, like a console. They come back when TV mode turns off.",
            tv.DeskScreensOff, v => Set(x => x with { Tv = x.Tv with { DeskScreensOff = v } })));
        display.Children.Add(Kit.Switch("Turn HDR on on the TV",
            "If the TV supports it. Turned back off when TV mode turns off.",
            tv.HdrInTvMode, v => Set(x => x with { Tv = x.Tv with { HdrInTvMode = v } })));
        display.Children.Add(Kit.Muted("Nothing is saved in Windows' display settings: when TV mode turns off, the app exits, or starts " +
                                       "again after a crash, your own layout comes back.", 11, new Thickness(0, 8, 0, 0)));
        Root.Children.Add(Kit.Card("While TV mode is on", null, display));
    }

    private static string ScreenLabel(ScreenDetails s) =>
        $"{s.Screen.HardwareId} · {s.Screen.Bounds.Width}×{s.Screen.Bounds.Height} · {s.ScalePercent} %{(s.Screen.IsPrimary ? " · main display" : "")}";

    private static async Task<string> TestAsync(TvSettings tv)
    {
        if (SettingsValidator.Validate(new AppSettings { Tv = tv }).FirstOrDefault(p => p.StartsWith("TV:", StringComparison.Ordinal)) is string problem)
        {
            return problem[3..].Trim();
        }
        try
        {
            TvObservation o = await TvDetectors.Create(tv).CheckAsync(CancellationToken.None);
            if (!o.Answers)
            {
                return "The TV doesn't answer on the network (off, or wrong name/address).";
            }
            return tv.Detection == TvDetection.PingOnly
                ? "The TV answers. ✓"
                : o.Input switch
                {
                    PcInput.Shown => "The TV answers and shows the PC. ✓",
                    PcInput.NotShown => "The TV answers and shows something else (switch it to the PC to check).",
                    _ => "The TV answers, but ADB couldn't ask it (network debugging on? PC allowed on the TV?).",
                };
        }
#pragma warning disable CA1031 // any failure is shown, not thrown
        catch (Exception e)
#pragma warning restore CA1031
        {
            return "Test failed: " + e.Message;
        }
    }
}
