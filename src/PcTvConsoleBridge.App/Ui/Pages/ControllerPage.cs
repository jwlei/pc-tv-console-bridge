using System.Windows;
using PcTvConsoleBridge.Platform.Input;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → Controller: status, whose console button counts, and keeping the TV game active while someone
/// works at the desk.</summary>
internal sealed class ControllerPage(SettingsDraft draft, Action openActions) : SettingsPageBase(draft)
{
    protected override void Build()
    {
        var pads = new Controllers();
        string status = !pads.IsAvailable ? "Xbox-style (XInput) controllers aren't available on this PC."
            : $"Xbox-style controller connected now: {(pads.AnyConnected() ? "yes" : "no")} · Xbox button readable: {(pads.CanReadGuide ? "yes" : "no")}";
        string ps;
        using (var hidPads = new HidPads())
        {
            hidPads.AnyConnected(TimeSpan.FromMilliseconds(Environment.TickCount64));
            IReadOnlyList<string> models = hidPads.ConnectedModels();
            ps = models.Count == 0 ? "PlayStation or Switch controller connected now: no"
                : "PlayStation or Switch controller connected now: " + string.Join(", ", models);
        }
        var actions = Kit.SmallButton("Open Actions", openActions);
        actions.HorizontalAlignment = HorizontalAlignment.Left;
        actions.Margin = new Thickness(0, 8, 0, 0);
        Root.Children.Add(Kit.Card("Controllers",
            "Xbox and compatible controllers, PlayStation controllers (DualShock 4, DualSense) and the Switch Pro Controller.",
            Kit.Body(status), Kit.Body(ps),
            Kit.Switch("PS and Home buttons work like the Xbox button",
                "Over USB or Bluetooth, alongside Steam, DS4Windows and games. Controllers hidden by HidHide can't be read. " +
                "Switch Pro Controller (experimental): over Bluetooth, or over USB while Steam uses it.",
                S.Controller.PlayStationButton, v => Set(x => x with { Controller = x.Controller with { PlayStationButton = v } })),
            Kit.Switch("Every controller can use the Xbox button",
                "Off: only player 1 – the first controller connected – switches the TV and opens the console home, so " +
                "a second player can't do it by accident. On: any controller's Xbox, PS or Home button does.",
                S.Controller.AnyControllerButton, v => Set(x => x with { Controller = x.Controller with { AnyControllerButton = v } })),
            Kit.Switch("Short rumble when the button works",
                "The controller buzzes briefly when the Xbox button did something, so you know without looking. Xbox-style " +
                "controllers only.",
                S.Controller.RumbleOnButton, v => Set(x => x with { Controller = x.Controller with { RumbleOnButton = v } })),
            Kit.Muted("What the button does: Settings → Behaviour. In PlayBridge's windows, the D-pad or left stick moves, " +
                      "A / ✕ selects and B / ○ closes."), actions));

        Root.Children.Add(Kit.Card("While you work at the desk", null,
            Kit.Switch("Keep the TV game active",
                "Most games stop reading the controller when you click something at the desk. This keeps the game and the " +
                "console home on the TV listening. Works with most games, not all.",
                S.Controller.KeepTvGameActive, v => Set(x => x with { Controller = x.Controller with { KeepTvGameActive = v } }))));
    }
}
