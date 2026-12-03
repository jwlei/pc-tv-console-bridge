using System.Windows;
using PcTvConsoleBridge.Platform.Input;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → Controller: status, and keeping the TV game active while someone works at the desk.</summary>
internal sealed class ControllerPage(SettingsDraft draft, Action openActions) : SettingsPageBase(draft)
{
    protected override void Build()
    {
        var pads = new Controllers();
        string status = !pads.IsAvailable ? "Xbox-style (XInput) controllers aren't available on this PC."
            : $"Xbox-style controller connected now: {(pads.AnyConnected() ? "yes" : "no")} · Xbox button readable: {(pads.CanReadGuide ? "yes" : "no")}";
        string ps;
        using (var psPads = new PlayStationPads())
        {
            psPads.AnyConnected(TimeSpan.FromMilliseconds(Environment.TickCount64));
            IReadOnlyList<string> models = psPads.ConnectedModels();
            ps = models.Count == 0 ? "PlayStation controller connected now: no" : "PlayStation controller connected now: " + string.Join(", ", models);
        }
        var actions = Kit.SmallButton("Open Actions", openActions);
        actions.HorizontalAlignment = HorizontalAlignment.Left;
        actions.Margin = new Thickness(0, 8, 0, 0);
        Root.Children.Add(Kit.Card("Controllers", "Xbox and compatible controllers, and PlayStation controllers (DualShock 4, DualSense).",
            Kit.Body(status), Kit.Body(ps),
            Kit.Switch("PS button works like the Xbox button",
                "Over USB or Bluetooth, alongside Steam, DS4Windows and games. Controllers hidden by HidHide can't be read.",
                S.Controller.PlayStationButton, v => Set(x => x with { Controller = x.Controller with { PlayStationButton = v } })),
            Kit.Muted("What the button does: Settings → Actions. In PlayBridge's windows, the D-pad or left stick moves, " +
                      "A / ✕ selects and B / ○ closes."), actions));

        Root.Children.Add(Kit.Card("While you work at the desk", null,
            Kit.Switch("Keep the TV game active",
                "Most games stop reading the controller when you click something at the desk. This keeps the game and the " +
                "console home on the TV listening. Works with most games, not all.",
                S.Controller.KeepTvGameActive, v => Set(x => x with { Controller = x.Controller with { KeepTvGameActive = v } }))));
    }
}
