using System.Windows;
using System.Windows.Controls;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Input;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → General (the first page): the everyday settings — start with Windows, notifications, language,
/// updates, hotkeys — plus running the setup again and removing the app's changes.</summary>
internal sealed class GeneralPage(SettingsDraft draft, Action runSetup, Action<bool, bool>? undoAll = null) : SettingsPageBase(draft)
{
    protected override void Build()
    {
        GeneralSettings g = S.General;
        Root.Children.Add(Kit.Card("General", null,
            Kit.Switch("Start with Windows", "Starts in the tray when you sign in.", g.StartWithWindows,
                v => Set(x => x with { General = x.General with { StartWithWindows = v } })),
            Kit.Switch("Notifications", "Short messages when something changes. Where and how big: Appearance.", g.ShowNotifications,
                v => Set(x => x with { General = x.General with { ShowNotifications = v } })),
            Kit.Switch("Check for updates",
                "Once a day, asks GitHub for the newest version and tells you about it. Nothing about you or your PC is sent.", g.CheckForUpdates,
                v => Set(x => x with { General = x.General with { CheckForUpdates = v } })),
            LanguageRow(g)));

        Root.Children.Add(Kit.Card("Hotkeys", "Type a combination such as Ctrl+Alt+Shift+T, Alt+F9 or Win+F12. Leave empty for none.",
            HotkeyRow("TV mode on/off", g.ToggleTvModeHotkey, v => x => x with { General = x.General with { ToggleTvModeHotkey = v } }),
            HotkeyRow("Move window to TV / desk", g.MoveWindowHotkey, v => x => x with { General = x.General with { MoveWindowHotkey = v } }),
            HotkeyRow("Mouse lock on/off", g.MouseLockHotkey, v => x => x with { General = x.General with { MouseLockHotkey = v } })));

        var setup = Kit.SmallButton("Run the setup", runSetup);
        setup.HorizontalAlignment = HorizontalAlignment.Left;
        setup.Margin = new Thickness(0, 4, 0, 0);
        Root.Children.Add(Kit.Card("Setup", "Step by step through the TV, sound and console home. Nothing changes until you finish it.", setup));

        if (undoAll is not null)
        {
            Root.Children.Add(UndoCard(undoAll));
        }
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
        text.Length == 0 ? "No hotkey."
        : Hotkey.Parse(text) is Hotkey h ? $"= {h.Display}" + (text.Contains("Oem102", StringComparison.OrdinalIgnoreCase) ? " (Oem102 is the < key next to Z)" : "")
        : "Not a valid hotkey yet.";

    private bool _undoSound = true, _undoData;

    /// <summary>Everything the app changed outside its folder, taken back in one go (then the app exits).</summary>
    private Border UndoCard(Action<bool, bool> undoAll)
    {
        var panel = new StackPanel();
        panel.Children.Add(Kit.Switch("Also reset every program's sound output",
            "Like the Reset button in Windows' “Volume mixer”: every program plays on the default output again, " +
            "including choices you made there yourself.",
            _undoSound, v => { _undoSound = v; Rebuild(); }));
        panel.Children.Add(Kit.Switch("Also delete my settings and logs", null, _undoData, v => { _undoData = v; Rebuild(); }));
        Button? undo = null;
        undo = Kit.SmallButton("Undo all changes and exit", () =>
        {
            if (undo!.Tag is not true)
            {
                undo.Tag = true;
                ((TextBlock)undo.Content).Text = "Click again to confirm";
                return;
            }
            undoAll(_undoSound, _undoData);
        });
        undo.HorizontalAlignment = HorizontalAlignment.Left;
        undo.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(undo);
        return Kit.Card("Before you uninstall",
            "Removes start with Windows and the full-resolution setting PlayBridge gave games, stops ADB, and closes PlayBridge.", panel);
    }

    private Grid LanguageRow(GeneralSettings g)
    {
        IReadOnlyList<string> available = Languages.Available(AppPaths.ForCurrentUser());
        var choices = new List<(string Value, string Label, bool Enabled)> { ("", "Same as Windows", true), ("en", "English", true) };
        choices.AddRange(available.Where(c => c != "en").Select(c => (c, CultureName(c), true)));
        return Kit.Row("Language",
            Kit.Dropdown(choices, g.Language, v => Set(x => x with { General = x.General with { Language = v } }), "Language", 260),
            available.Count == 0 ? "Only English so far. Windows opened after a change use the new language." : "Windows opened after a change use the new language.");
    }

    private static string CultureName(string code)
    {
        try
        {
            return System.Globalization.CultureInfo.GetCultureInfo(code).NativeName;
        }
        catch (System.Globalization.CultureNotFoundException)
        {
            return code;
        }
    }
}
