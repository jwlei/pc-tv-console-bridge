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

        var display = new StackPanel();
        display.Children.Add(Kit.Switch("Make the TV the main display",
            "For games that always open on the main display (many older and Unity games). The taskbar moves to the TV meanwhile.",
            tv.TvMainDisplay, v => Set(x => x with { Tv = x.Tv with { TvMainDisplay = v } })));
        display.Children.Add(Kit.Switch("Turn off the desk screens",
            tv.Detection == TvDetection.Manual
                ? "Needs automatic TV detection (below), so the screens come back on when the TV leaves the PC."
                : "Only the TV stays on, like a console.",
            tv.DeskScreensOff, v => Set(x => x with { Tv = x.Tv with { DeskScreensOff = v } })));
        display.Children.Add(Kit.Switch("Turn on HDR on the TV",
            "If the TV supports HDR.",
            tv.HdrInTvMode, v => Set(x => x with { Tv = x.Tv with { HdrInTvMode = v } })));
        Root.Children.Add(Kit.Card("While TV mode is on",
            "Temporary: your own display layout comes back when TV mode turns off, when PlayBridge exits, and after a crash.", display));

        // TV screen
        var tvChoices = screens.Screens.Select(s => (s.Screen.HardwareId, ScreenLabel(s), true)).ToList();
        if (tv.ScreenId.Length == 0)
        {
            tvChoices.Insert(0, ("", "Choose the TV's screen", false));
        }
        UIElement tvScreen = tvChoices.Count == 0
            ? Kit.Muted("No screens found.")
            : Kit.Dropdown(tvChoices, tv.ScreenId, id => Set(x => x with { Tv = x.Tv with { ScreenId = id } }), "TV screen", 420);
        var identify = Kit.SmallButton("Identify screens", () => IdentifyWindow.ShowAll(screens));
        identify.HorizontalAlignment = HorizontalAlignment.Left;
        identify.Margin = new Thickness(0, 6, 0, 0);
        var tvCard = Kit.Card("TV screen", "Which screen is the TV. Recognised by its hardware ID, so it stays right when Windows renumbers screens.",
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
        Root.Children.Add(Kit.Card("Desk screen", "Where windows go when they leave the TV, unless they remember their own place.",
            Kit.Dropdown(deskChoices, S.Desk.MainScreenId, id => Set(x => x with { Desk = x.Desk with { MainScreenId = id } }), "Desk screen", 420)));

        // Detection
        var detection = new StackPanel();
        detection.Children.Add(Kit.Group("Method", first: true));
        detection.Children.Add(Kit.Dropdown(
            [
                (TvDetection.AndroidTvAdb, "Android / Google TV (ADB)", true), (TvDetection.Roku, "Roku TV", true),
                (TvDetection.LgWebOs, "LG webOS (experimental)", true), (TvDetection.Cec, "HDMI-CEC adapter (experimental)", true),
                (TvDetection.PingOnly, "Ping only", true), (TvDetection.Manual, "Manual", true),
            ],
            tv.Detection, d => Set(x => x with { Tv = x.Tv with { Detection = d } }), "TV detection", 420));
        detection.Children.Add(Kit.Muted(tv.Detection switch
        {
            TvDetection.AndroidTvAdb => "The TV tells over the network which input it shows. Needs network debugging on the TV " +
                                        "(Developer options) and ADB from Google's platform-tools.",
            TvDetection.PingOnly => "The TV answering on the network counts as showing the PC. It can't tell inputs apart.",
            TvDetection.Roku => "The TV tells over the network which input it shows. On the TV: Settings → System → Advanced system " +
                                "settings → Control by mobile apps → Network access: Default.",
            TvDetection.LgWebOs => "The TV tells over the network which input it shows; it asks once to allow PlayBridge. Not yet tried " +
                                   "on a real LG TV: please report how it works.",
            TvDetection.Cec => "Needs a Pulse-Eight USB-CEC adapter and libCEC. The TV being on counts as showing the PC. Not yet tried " +
                               "on real hardware: please report how it works.",
            _ => "TV mode only switches with the hotkey, the tray menu or the Xbox button.",
        }, 11, new Thickness(0, 4, 0, 4)));
        if (tv.Detection == TvDetection.AndroidTvAdb)
        {
            var guide = Kit.SmallButton("ADB setup guide", Guides.OpenAdb);
            guide.HorizontalAlignment = HorizontalAlignment.Left;
            guide.Margin = new Thickness(0, 2, 0, 4);
            guide.ToolTip = "Step by step, in the README on GitHub";
            detection.Children.Add(guide);
        }
        if (tv.Detection is not (TvDetection.Manual or TvDetection.Cec))
        {
            detection.Children.Add(Kit.Group("Address"));
            detection.Children.Add(Kit.Row("TV name or address",
                Kit.Field(tv.Host, v => Type(x => x with { Tv = x.Tv with { Host = v } }), "TV name or address"),
                "Its network name (e.g. living-room-tv) or IP address. Give it a fixed address in your router for best results."));
            detection.Children.Add(Kit.Row("Fallback address",
                Kit.Field(tv.FallbackIp, v => Type(x => x with { Tv = x.Tv with { FallbackIp = v } }), "Fallback address"),
                "Optional. Used when the name can't be found."));
        }
        if (tv.Detection == TvDetection.AndroidTvAdb)
        {
            TextBox adb = Kit.Field(tv.AdbPath, v => Type(x => x with { Tv = x.Tv with { AdbPath = v } }), "ADB program (adb.exe)");
            detection.Children.Add(Kit.Group("ADB"));
            detection.Children.Add(Kit.Row("ADB (adb.exe)", UiKit.FieldWithButtons(adb,
                Kit.SmallButton("Find", () =>
                {
                    if (AdbTools.FindAdb() is string found)
                    {
                        Set(x => x with { Tv = x.Tv with { AdbPath = found } });
                    }
                    else
                    {
                        MessageBox.Show(Window.GetWindow(this), "ADB (adb.exe) wasn't found. Download Google's platform-tools, unzip them, then use Browse. The ADB setup guide shows each step.",
                            "PlayBridge");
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
                ? $"Learned: \"{tv.AdbInputSetting}\" = {tv.PcInputId}" + (tv.AdbViewerActivity.Length > 0 ? $", viewer {tv.AdbViewerActivity}" : "")
                : tv.AdbViewerActivity.Length > 0 ? $"Learned: viewer {tv.AdbViewerActivity} (any input counts)" : "Not learned yet: every HDMI input counts as the PC.";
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
            detection.Children.Add(Kit.Row("PC input", learnRow, "Teaches PlayBridge which input is the PC, so other inputs don't count."));
            detection.Children.Add(Kit.Switch("Stop ADB when PlayBridge exits",
                "ADB leaves a small helper running on this PC. Turn this off if you use other Android tools.",
                tv.StopAdbOnExit, v => Set(x => x with { Tv = x.Tv with { StopAdbOnExit = v } })));
        }
        if (tv.Detection is TvDetection.Roku or TvDetection.LgWebOs)
        {
            bool lg = tv.Detection == TvDetection.LgWebOs;
            var inputRow = new StackPanel();
            inputRow.Children.Add(Kit.Field(tv.PcInputId, v => Type(x => x with { Tv = x.Tv with { PcInputId = v } }), "PC input", 260));
            var status = Kit.Muted(lg && tv.LgClientKey.Length == 0 ? "Not paired yet." : "", 11);
            var read = Kit.SmallButton(lg ? "Pair and use the input showing now" : "Use the input showing now", async () =>
            {
                status.Text = lg ? "Allow the app on the TV…" : "Asking the TV…";
                if (lg)
                {
                    (string? key, string? cert, string? input, string? problem) = await LgRemote.PairAsync(S.Tv, CancellationToken.None);
                    if (problem is not null || key is null)
                    {
                        status.Text = "Couldn't pair: " + (problem ?? "no key");
                        return;
                    }
                    Set(x => x with { Tv = x.Tv with { LgClientKey = key, LgCertificate = cert ?? "", PcInputId = input ?? x.Tv.PcInputId } });
                }
                else if (await RokuRemote.CurrentInputAsync(S.Tv, CancellationToken.None) is string input)
                {
                    Set(x => x with { Tv = x.Tv with { PcInputId = input } });
                }
                else
                {
                    status.Text = "The TV didn't answer (check its address and \u201cControl by mobile apps\u201d).";
                }
            });
            read.HorizontalAlignment = HorizontalAlignment.Left;
            read.Margin = new Thickness(0, 6, 0, 0);
            inputRow.Children.Add(read);
            inputRow.Children.Add(status);
            detection.Children.Add(Kit.Group("PC input"));
            detection.Children.Add(Kit.Row("PC input", inputRow,
                (lg ? "e.g. com.webos.app.hdmi1" : "e.g. tvinput.hdmi1") + ". Switch the TV to the PC, then press the button. Empty = any HDMI input counts."));
        }
        if (tv.Detection == TvDetection.Cec)
        {
            TextBox cec = Kit.Field(tv.CecClientPath, v => Type(x => x with { Tv = x.Tv with { CecClientPath = v } }), "cec-client.exe");
            detection.Children.Add(Kit.Group("Adapter"));
            detection.Children.Add(Kit.Row("cec-client.exe", UiKit.FieldWithButtons(cec, Kit.SmallButton("Browse…", () =>
            {
                if (UiKit.PickExe("Choose cec-client.exe", tv.CecClientPath) is string picked)
                {
                    Set(x => x with { Tv = x.Tv with { CecClientPath = picked } });
                }
            })), "From libCEC (Pulse-Eight). The adapter sits between the PC and the TV's HDMI input."));
        }
        if (tv.Detection != TvDetection.Manual)
        {
            detection.Children.Add(Kit.Group("Timing and test"));
            detection.Children.Add(Kit.Row("TV mode off after",
                Kit.Field(tv.OffDelaySeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    v => Type(x => x with { Tv = x.Tv with { OffDelaySeconds = ParseInt(v, -1) } }), "Seconds before TV mode turns off", 100),
                "Seconds the TV must be off or on another input before TV mode turns off."));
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
        Root.Children.Add(Kit.Card("TV detection", "How PlayBridge finds out that the TV is showing the PC.", detection));
        if (tv.Detection != TvDetection.Manual)
        {
            Root.Children.Add(WakeCard(tv));
        }

    }

    private static string ScreenLabel(ScreenDetails s) =>
        $"{s.Screen.HardwareId} · {s.Screen.Bounds.Width}×{s.Screen.Bounds.Height} · {s.ScalePercent} %{(s.Screen.IsPrimary ? " · main display" : "")}";

    private IReadOnlyList<string> _inputs = [];
    private string _findResult = "";

    /// <summary>"Wake the TV with the controller": the Xbox button's "wake the TV" action (the same switch as in Settings →
    /// Actions → Xbox button) and what it needs.</summary>
    private Border WakeCard(TvSettings tv)
    {
        var wake = new StackPanel();
        wake.Children.Add(Kit.Switch("Xbox / PS button wakes the TV",
            "When the TV is off or on another input, the button turns it on and switches it to the PC.", S.Actions.XboxButton.WakeTv,
            v => Set(x => x with { Actions = x.Actions with { XboxButton = x.Actions.XboxButton with { WakeTv = v } } })));
        wake.Children.Add(Kit.Muted(tv.Detection switch
        {
            TvDetection.AndroidTvAdb => "The TV must stay reachable in standby: turn on \u201cnetwork standby\u201d or Wake-on-LAN in its settings.",
            TvDetection.Roku => "On the TV: Settings → System → Power → Fast TV start on.",
            TvDetection.LgWebOs => "On the TV: Quick Start+ and \u201cTurn on via Wi-Fi\u201d on.",
            TvDetection.Cec => "The TV is turned on over HDMI-CEC and the PC made the active input.",
            _ => "Uses Wake-on-LAN, if the TV supports it.",
        }, 11, new Thickness(0, 4, 0, 6)));
        if (tv.Detection != TvDetection.Cec)
        {
            wake.Children.Add(Kit.Row("Network address",
                Kit.Field(tv.MacAddress, v => Type(x => x with { Tv = x.Tv with { MacAddress = v } }), "TV network (MAC) address", 260),
                "For Wake-on-LAN (e.g. AA:BB:CC:DD:EE:FF). Find fills it in."));
        }
        if (tv.Detection == TvDetection.AndroidTvAdb)
        {
            var inputs = new StackPanel();
            IReadOnlyList<string> shown = _inputs.Count > 0 ? _inputs : tv.AdbSwitchInputId.Length > 0 ? [tv.AdbSwitchInputId] : [];
            if (shown.Count > 0)
            {
                inputs.Children.Add(Kit.Dropdown(shown.Select(i => (i, InputLabel(i), true)), tv.AdbSwitchInputId,
                    i => Set(x => x with { Tv = x.Tv with { AdbSwitchInputId = i } }), "Input to switch to", 260));
            }
            else
            {
                inputs.Children.Add(Kit.Muted("Not set yet: press Find while the TV is on.", 11));
            }
            wake.Children.Add(Kit.Row("Input to switch to", inputs, "The TV's inputs as Android names them (HWnn). Find picks the PC's when it knows it."));
        }
        if (tv.Detection != TvDetection.Cec)
        {
            var result = Kit.Muted(_findResult, 11);
            var find = Kit.SmallButton("Find", async () =>
            {
                result.Text = "Asking the TV…";
                (IReadOnlyList<string> found, string? mac, string? problem) = await AdbRemote.FindAsync(S.Tv, CancellationToken.None);
                _inputs = found;
                string? pick = AndroidTvInputs.PickForPc(found, S.Tv.PcInputId);
                _findResult = problem ?? $"Found {(mac is null ? "no network address" : "the network address")}" +
                              (S.Tv.Detection == TvDetection.AndroidTvAdb ? $" and {found.Count} input(s)" + (pick is null ? "; pick the PC's." : "; the PC's is picked.") : ".");
                Set(x => x with
                {
                    Tv = x.Tv with
                    {
                        MacAddress = mac ?? x.Tv.MacAddress,
                        AdbSwitchInputId = x.Tv.AdbSwitchInputId.Length > 0 && found.Contains(x.Tv.AdbSwitchInputId) ? x.Tv.AdbSwitchInputId : pick ?? x.Tv.AdbSwitchInputId,
                    },
                });
            });
            find.HorizontalAlignment = HorizontalAlignment.Left;
            find.Margin = new Thickness(0, 8, 0, 0);
            wake.Children.Add(find);
            wake.Children.Add(result);
        }
        return Kit.Card("Wake the TV with the controller", null, wake);
    }

    /// <summary>"…/HW15" → "HW15 (the PC)" when it's the learned PC input.</summary>
    private string InputLabel(string id)
    {
        string name = id.Split('/')[^1];
        return AndroidTvInputs.PickForPc([id], S.Tv.PcInputId) is not null ? name + " (the PC)" : name;
    }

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
                    _ => tv.Detection switch
                    {
                        TvDetection.Roku => "The TV answers, but its control API didn't (Control by mobile apps → Network access?).",
                        TvDetection.LgWebOs => "The TV answers, but its control connection didn't (paired? press \u201cPair\u201d above).",
                        TvDetection.Cec => "cec-client didn't report the TV's power (adapter connected? right cec-client.exe?).",
                        _ => "The TV answers, but ADB couldn't ask it (network debugging on? PC allowed on the TV?).",
                    },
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
