using System.Windows;
using System.Windows.Controls;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Input;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Processes;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → General: start with Windows, notifications, hotkeys, and diagnostics (log, self-test, setup).</summary>
/// <summary>What the General page asks the app to do (each returns a message for the user).</summary>
internal sealed record SupportCallbacks(Func<string, string> Export, Func<string, string> Import, Func<string, Task<string>> SaveBugReport);

internal sealed class GeneralPage(SettingsDraft draft, AppPaths paths, Action runSetup, Action<bool, bool>? undoAll = null,
    SupportCallbacks? support = null) : SettingsPageBase(draft)
{
    private string _report = "";

    protected override void Build()
    {
        GeneralSettings g = S.General;
        Root.Children.Add(Kit.Card("General", null,
            Kit.Switch("Start with Windows", "Only for your user; no administrator rights.", g.StartWithWindows,
                v => Set(x => x with { General = x.General with { StartWithWindows = v } })),
            Kit.Switch("Show notifications", "Small messages at the bottom right of your desk screen.", g.ShowNotifications,
                v => Set(x => x with { General = x.General with { ShowNotifications = v } })),
            LanguageRow(g),
            Kit.Switch("Check for new versions",
                "Once a day, asks GitHub (api.github.com) for the latest release and tells you when there is a newer one. " +
                "Nothing about you or your PC is sent.", g.CheckForUpdates,
                v => Set(x => x with { General = x.General with { CheckForUpdates = v } }))));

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
        Root.Children.Add(Kit.Card("Diagnostics", "The log records decisions and program names only (never what you type or window titles). The self-test only reads; it changes nothing.",
            buttons, reportBox));
        if (support is not null)
        {
            Root.Children.Add(SupportCard(support));
        }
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
        text.Length == 0 ? "No hotkey." : Hotkey.Parse(text) is Hotkey h ? $"= {h.Display}" : "Not a valid hotkey yet.";

    private bool _undoSound = true, _undoData;

    /// <summary>Everything the app changed outside its folder, taken back in one go (then the app exits).</summary>
    private System.Windows.Controls.Border UndoCard(Action<bool, bool> undoAll)
    {
        var panel = new StackPanel();
        panel.Children.Add(Kit.Switch("Also reset every program's sound output",
            "Like the Reset button in Windows' “App volume and device preferences”: games the app sent to the TV play on " +
            "the default output again, including ones that aren't running. Choices you made there by hand are reset too.",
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
        return Kit.Card("Remove the app's changes",
            "Before uninstalling: removes start with Windows and the full-resolution setting it gave games, stops adb, and " +
            "optionally resets sound outputs and deletes your settings. The same as running it with --uninstall.", panel);
    }

    private string _supportMessage = "";

    private System.Windows.Controls.Border SupportCard(SupportCallbacks support)
    {
        var message = Kit.Muted(_supportMessage, 11, new Thickness(0, 6, 0, 0));
        void Show(string text)
        {
            _supportMessage = text;
            message.Text = text;
        }
        var buttons = new WrapPanel();
        buttons.Children.Add(Kit.SmallButton("Export settings…", () =>
        {
            var d = new Microsoft.Win32.SaveFileDialog { FileName = "pc-tv-console-bridge-settings.json", Filter = "Settings (*.json)|*.json" };
            if (d.ShowDialog(Window.GetWindow(this)) == true)
            {
                Show(Safe(() => support.Export(d.FileName)));
            }
        }));
        buttons.Children.Add(Kit.SmallButton("Import settings…", () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Settings (*.json)|*.json" };
            if (d.ShowDialog(Window.GetWindow(this)) == true)
            {
                Show(Safe(() => support.Import(d.FileName)));
                Rebuild();
            }
        }));
        buttons.Children.Add(Kit.SmallButton("Save a bug report file…", async () =>
        {
            var d = new Microsoft.Win32.SaveFileDialog { FileName = "pc-tv-console-bridge-report.zip", Filter = "Zip (*.zip)|*.zip" };
            if (d.ShowDialog(Window.GetWindow(this)) == true)
            {
                Show("Collecting… (the self-test asks the TV, a few seconds)");
                try
                {
                    Show(await support.SaveBugReport(d.FileName));
                }
                catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
                {
                    Show("Couldn't save it: " + e.Message);
                }
            }
        }));
        foreach (UIElement b in buttons.Children)
        {
            ((FrameworkElement)b).Margin = new Thickness(0, 0, 8, 6);
        }
        return Kit.Card("Settings and bug reports",
            "Move your settings to another PC, or save a file for a bug report: self-test, logs and settings with your addresses, " +
            "names and screen IDs removed.", buttons, message);
    }

    private static string Safe(Func<string> action)
    {
        try
        {
            return action();
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            return "Couldn't do it: " + e.Message;
        }
    }

    private Grid LanguageRow(GeneralSettings g)
    {
        IReadOnlyList<string> available = Languages.Available(paths);
        var choices = new List<(string Value, string Label, bool Enabled)> { ("", "Windows' language", true), ("en", "English", true) };
        choices.AddRange(available.Where(c => c != "en").Select(c => (c, CultureName(c), true)));
        var panel = new StackPanel();
        panel.Children.Add(Kit.Choices(choices, g.Language, v => Set(x => x with { General = x.General with { Language = v } }), "Language"));
        panel.Children.Add(Kit.Muted(available.Count == 0
            ? "Only English so far. Translations are JSON files in a “lang” folder (see the README); windows opened after a change use the new language."
            : "Windows opened after a change use the new language.", 11));
        return Kit.Row("Language", panel);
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
