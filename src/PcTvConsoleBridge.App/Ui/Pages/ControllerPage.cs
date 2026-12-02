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
            : $"Controller connected now: {(pads.AnyConnected() ? "yes" : "no")} · Xbox button readable: {(pads.CanReadGuide ? "yes" : "no")}";
        var actions = Kit.SmallButton("Open Actions", openActions);
        actions.HorizontalAlignment = HorizontalAlignment.Left;
        actions.Margin = new Thickness(0, 8, 0, 0);
        Root.Children.Add(Kit.Card("Controller", "Xbox and compatible (XInput) controllers. PlayStation controllers work through Steam Input or DS4Windows.",
            Kit.Body(status), Kit.Muted("What the Xbox button does is set in Settings → Actions."), actions));

        Root.Children.Add(Kit.Card("While you work at the desk", null,
            Kit.Switch("Keep the TV game active",
                "Windows has one active window; most games stop reading the controller without it. This tells the game (and the " +
                "console home) on the TV that it's still active when you click at the desk. Most games accept it; some don't.",
                S.Controller.KeepTvGameActive, v => Set(x => x with { Controller = x.Controller with { KeepTvGameActive = v } }))));
    }
}
