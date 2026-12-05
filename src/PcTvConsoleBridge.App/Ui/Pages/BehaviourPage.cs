using System.Windows;
using System.Windows.Controls;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Platform.Tv;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → Behaviour: what happens on each trigger (TV switches, Xbox button…), what changes while TV mode
/// is on, waking the TV with the controller, and full resolution on the TV.</summary>
internal sealed class BehaviourPage(SettingsDraft draft, Action? forgetAnswers = null) : SettingsPageBase(draft)
{
    private IReadOnlyList<string> _inputs = [];
    private string _findResult = "";

    protected override void Build()
    {
        // The trigger cards edit the same draft as the cards below ("wake the TV" is on both): every change rebuilds
        // the whole page, so neither shows an old value.
        Root.Children.Add(new ActionsPage(S.Actions, S.Tv.Detection, ConsoleHomeNames.Of(S.Launcher),
            a => Set(x => x with { Actions = a })));
        Root.Children.Add(WhileTvModeCard(S.Tv));
        Root.Children.Add(WhileTvModeOffCard(S.Tv));
        if (S.Tv.Detection != TvDetection.Manual)
        {
            Root.Children.Add(WakeCard(S.Tv));
        }
        Root.Children.Add(FullResolutionCard(S.Games));
        Root.Children.Add(ActionsPage.ResetButton(this, () => Set(x => x with { Actions = new ActionSettings() })));
    }

    private Border WhileTvModeCard(TvSettings tv)
    {
        var display = new StackPanel();
        display.Children.Add(Kit.Switch("Make the TV the main display",
            "For games that always open on the main display (many older and Unity games). Meanwhile the taskbar and new " +
            "windows go to the TV, and Windows may rearrange your desktop icons.",
            tv.TvMainDisplay, v => Set(x => x with { Tv = x.Tv with { TvMainDisplay = v } })));
        display.Children.Add(Kit.Switch("Turn off the desk screens",
            tv.Detection == TvDetection.Manual
                ? "Needs automatic TV detection (Settings → TV), so the screens come back on when the TV leaves the PC."
                : "Only the TV stays on, like a console.",
            tv.DeskScreensOff, v => Set(x => x with { Tv = x.Tv with { DeskScreensOff = v } })));
        display.Children.Add(Kit.Switch("Turn on HDR on the TV",
            "If the TV supports HDR.",
            tv.HdrInTvMode, v => Set(x => x with { Tv = x.Tv with { HdrInTvMode = v } })));
        return Kit.Card("While TV mode is on",
            "Temporary: your own display layout comes back when TV mode turns off, when PlayBridge exits, and after a crash.", display);
    }

    private Border WhileTvModeOffCard(TvSettings tv) =>
        Kit.Card("While TV mode is off",
            "TVs stay connected to Windows when they are off or on another input.",
            Kit.Switch("Disconnect the TV from Windows",
                tv.Detection == TvDetection.Manual
                    ? "Needs automatic TV detection (Settings → TV), so the TV comes back when it shows the PC."
                    : "Then nothing can be dragged onto it (no more windows jumping to its scaling) and the mouse can't get lost " +
                      "there. It comes back when the TV shows the PC, and on Settings' TV and Sound pages. Screens blink briefly when " +
                      "TV mode switches; switched to the PC by hand, the TV shows \"no signal\" for a few seconds.",
                tv.DisconnectOutsideTvMode, v => Set(x => x with { Tv = x.Tv with { DisconnectOutsideTvMode = v } })));

    /// <summary>"Wake the TV with the controller": the Xbox button's "wake the TV" action (the same switch as on the Xbox
    /// button card above) and what it needs.</summary>
    private Border WakeCard(TvSettings tv)
    {
        var wake = new StackPanel();
        wake.Children.Add(Kit.Switch("Xbox / PS button wakes the TV",
            "When the TV is off or on another input, the button turns it on and switches it to the PC.", S.Actions.XboxButton.WakeTv,
            v => Set(x => x with { Actions = x.Actions with { XboxButton = x.Actions.XboxButton with { WakeTv = v } } })));
        wake.Children.Add(Kit.Muted(tv.Detection switch
        {
            TvDetection.AndroidTvAdb => "The TV must stay reachable in standby: turn on “network standby” or Wake-on-LAN in its settings.",
            TvDetection.Roku => "On the TV: Settings → System → Power → Fast TV start on.",
            TvDetection.LgWebOs => "On the TV: Quick Start+ and “Turn on via Wi-Fi” on.",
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

    private Border FullResolutionCard(GameSettings g)
    {
        var full = new StackPanel();
        full.Children.Add(Kit.Choices(
            [
                (FullResolutionMode.Ask, "Ask for each game", true),
                (FullResolutionMode.Automatic, "Always", true),
                (FullResolutionMode.Off, "Never", true),
            ],
            g.FullResolution, m => Set(x => x with { Games = x.Games with { FullResolution = m } }), "Full resolution on the TV"));
        full.Children.Add(Kit.Muted(g.FullResolution switch
        {
            FullResolutionMode.Ask => "When a game sees a scaled-down TV, PlayBridge asks whether to fix it.",
            FullResolutionMode.Automatic => "Games that see a scaled-down TV are fixed without asking.",
            _ => "Nothing is changed, and the setting is removed again from games PlayBridge changed.",
        }, 11, new Thickness(0, 4, 0, 0)));
        if (g.FullResolution == FullResolutionMode.Ask && forgetAnswers is not null)
        {
            Button? forget = null;
            forget = Kit.SmallButton("Ask again for games I said no to", () =>
            {
                forgetAnswers();
                int at = full.Children.IndexOf(forget);
                full.Children.RemoveAt(at);
                full.Children.Insert(at, Kit.Muted("Done: those games will be asked about again.", 11, new Thickness(0, 8, 0, 0)));
            });
            forget.Margin = new Thickness(0, 8, 0, 0);
            forget.HorizontalAlignment = HorizontalAlignment.Left;
            full.Children.Add(forget);
        }
        return Kit.Card("Full resolution on the TV",
            "When the TV uses more scaling than your desk screen (e.g. 300 % vs 100 %), many older games see only part of the TV's " +
            "resolution (1280×720 instead of 4K) and look blurry. The fix is Windows' “Override high DPI scaling” for that " +
            "game, from its next start. At the desk, its text may then look smaller.", full);
    }
}
