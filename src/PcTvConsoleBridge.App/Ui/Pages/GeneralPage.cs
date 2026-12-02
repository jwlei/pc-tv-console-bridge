using System.Windows;
using System.Windows.Controls;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Input;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Processes;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → General: start with Windows, notifications, hotkeys, and diagnostics (log, self-test, setup).</summary>
internal sealed class GeneralPage(SettingsDraft draft, AppPaths paths, Action runSetup) : SettingsPageBase(draft)
{
    private string _report = "";

    protected override void Build()
    {
        GeneralSettings g = S.General;
        Root.Children.Add(Kit.Card("General", null,
            Kit.Switch("Start with Windows", "Only for your user; no administrator rights.", g.StartWithWindows,
                v => Set(x => x with { General = x.General with { StartWithWindows = v } })),
            Kit.Switch("Show notifications", "Small messages at the bottom right of your desk screen.", g.ShowNotifications,
                v => Set(x => x with { General = x.General with { ShowNotifications = v } }))));

        Root.Children.Add(Kit.Card("Hotkeys", "Format: Ctrl+Alt+Shift+T, Alt+F9, Win+F12… (Oem102 is the < key left of Z, only on European keyboards). " +
                                              "Leave empty for none. A hotkey another program already uses can't be taken.",
            HotkeyRow("TV mode on/off", g.ToggleTvModeHotkey, v => x => x with { General = x.General with { ToggleTvModeHotkey = v } }),
            HotkeyRow("Move window to TV / desk", g.MoveWindowHotkey, v => x => x with { General = x.General with { MoveWindowHotkey = v } }),
            HotkeyRow("Mouse lock", g.MouseLockHotkey, v => x => x with { General = x.General with { MouseLockHotkey = v } })));

        var buttons = new WrapPanel();
        buttons.Children.Add(Kit.SmallButton("Open log", () => SafeProcess.Start(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe"), [paths.LogFile])));
        buttons.Children.Add(Kit.SmallButton("Open settings folder", () => SafeProcess.Start(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), [paths.DataFolder])));
        var reportBox = new TextBox
        {
            Text = _report,
            Style = (Style)FindResource("Field"),
            IsReadOnly = true,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            FontSize = 11,
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Visibility = _report.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
            Margin = new Thickness(0, 8, 0, 0),
        };
        buttons.Children.Add(Kit.SmallButton("Run self-test", async () =>
        {
            reportBox.Visibility = Visibility.Visible;
            reportBox.Text = "Running…";
            _report = await Task.Run(() => SelfTest.Run(paths));
            reportBox.Text = _report;
        }));
        buttons.Children.Add(Kit.SmallButton("Run setup again", runSetup));
        foreach (UIElement b in buttons.Children)
        {
            ((FrameworkElement)b).Margin = new Thickness(0, 0, 8, 6);
        }
        Root.Children.Add(Kit.Card("Diagnostics", "The log records decisions only (never what you type). The self-test only reads; it changes nothing.",
            buttons, reportBox));
    }

    private Grid HotkeyRow(string label, string value, Func<string, Func<AppSettings, AppSettings>> change)
    {
        var hint = Kit.Muted(Describe(value));
        var field = Kit.Field(value, v =>
        {
            Type(change(v));
            hint.Text = Describe(v);
        }, label, 220);
        field.HorizontalAlignment = HorizontalAlignment.Left;
        var stack = new StackPanel();
        stack.Children.Add(field);
        stack.Children.Add(hint);
        return Kit.Row(label, stack);
    }

    private static string Describe(string text) =>
        text.Length == 0 ? "No hotkey." : Hotkey.Parse(text) is Hotkey h ? $"= {h.Display}" : "Not a valid hotkey yet.";
}
