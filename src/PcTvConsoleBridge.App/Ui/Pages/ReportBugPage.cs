using System.Windows;
using System.Windows.Controls;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Platform.Processes;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>What the Report a bug page asks the app to do (each returns a message for the user).</summary>
internal sealed record SupportCallbacks(Func<string, string> Export, Func<string, string> Import, Func<string, Task<string>> SaveBugReport);

/// <summary>Settings → Report a bug (at the bottom of the list): the bug-report file and a pre-filled GitHub issue,
/// diagnostics (log, self-test), and moving settings to another PC.</summary>
internal sealed class ReportBugPage(SettingsDraft draft, AppPaths paths, SupportCallbacks? support = null) : SettingsPageBase(draft)
{
    /// <summary>The repository's bug form; only the version field is filled in (nothing personal).</summary>
    public const string IssueFormUrl = "https://github.com/jwlei/pc-tv-console-bridge/issues/new?template=bug_report.yml";

    private string _report = "";
    private string _supportMessage = "";

    protected override void Build()
    {
        var message = Kit.Muted(_supportMessage, 12, new Thickness(0, 6, 0, 0));
        void Show(string text)
        {
            _supportMessage = text;
            message.Text = text;
        }

        if (support is not null)
        {
            var save = Kit.SmallButton("1. Save a bug report file…", async () =>
            {
                var d = new Microsoft.Win32.SaveFileDialog { FileName = "playbridge-bug-report.zip", Filter = "Zip (*.zip)|*.zip" };
                if (d.ShowDialog(Window.GetWindow(this)) == true)
                {
                    Show("Collecting… (the self-test asks the TV: a few seconds)");
                    try
                    {
                        Show(await support.SaveBugReport(d.FileName));
                    }
                    catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
                    {
                        Show("Couldn't save it: " + e.Message);
                    }
                }
            });
            var open = Kit.SmallButton("2. Open a bug report on GitHub", () => OpenIssueForm());
            var steps = new WrapPanel();
            foreach (Button b in new[] { save, open })
            {
                b.Margin = new Thickness(0, 0, 8, 6);
                steps.Children.Add(b);
            }
            Root.Children.Add(Kit.Card("Report a bug",
                "Save the file, open the form on GitHub (a free account is needed), describe what happened and drag the file into it. " +
                "The file holds the self-test, logs and settings with IP and network addresses, the TV's name, screen IDs, your user " +
                "name and keys removed. Have a look at it before you send it.",
                steps, message));
        }

        var buttons = new WrapPanel();
        buttons.Children.Add(Kit.SmallButton("Open the log", () => SafeProcess.Start(System.IO.Path.Combine(Environment.SystemDirectory, "notepad.exe"), [paths.LogFile])));
        buttons.Children.Add(Kit.SmallButton("Open the settings folder", () => SafeProcess.Start(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), [paths.DataFolder])));
        var reportBox = new TextBox
        {
            Text = _report,
            Style = (Style)FindResource("Field"),
            IsReadOnly = true,
            FontFamily = new System.Windows.Media.FontFamily("Consolas"),
            FontSize = 12,
            MaxHeight = 320,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Visibility = _report.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
            Margin = new Thickness(0, 8, 0, 0),
        };
        buttons.Children.Add(Kit.SmallButton("Run the self-test", async () =>
        {
            reportBox.Visibility = Visibility.Visible;
            reportBox.Text = "Running…";
            _report = await Task.Run(() => SelfTest.Run(paths));
            reportBox.Text = _report;
        }));
        foreach (UIElement b in buttons.Children)
        {
            ((FrameworkElement)b).Margin = new Thickness(0, 0, 8, 6);
        }
        Root.Children.Add(Kit.Card("Diagnostics",
            "The log lists what PlayBridge decided and did, with program names only (never what you type or window titles). " +
            "The self-test checks screens, TV, sound and controllers without changing anything.",
            buttons, reportBox));

        if (support is not null)
        {
            var backup = new WrapPanel();
            backup.Children.Add(Kit.SmallButton("Export settings…", () =>
            {
                var d = new Microsoft.Win32.SaveFileDialog { FileName = "playbridge-settings.json", Filter = "Settings (*.json)|*.json" };
                if (d.ShowDialog(Window.GetWindow(this)) == true)
                {
                    Show(Safe(() => support.Export(d.FileName)));
                }
            }));
            backup.Children.Add(Kit.SmallButton("Import settings…", () =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Filter = "Settings (*.json)|*.json" };
                if (d.ShowDialog(Window.GetWindow(this)) == true)
                {
                    Show(Safe(() => support.Import(d.FileName)));
                    Rebuild();
                }
            }));
            foreach (UIElement b in backup.Children)
            {
                ((FrameworkElement)b).Margin = new Thickness(0, 0, 8, 6);
            }
            Root.Children.Add(Kit.Card("Back up settings", "Save your settings to a file, or load them on another PC. The file contains your TV's address.",
                backup));
        }
    }

    /// <summary>Opens GitHub's bug form with the app and Windows version filled in.</summary>
    private static void OpenIssueForm()
    {
        string version = $"{SupportTools.Version}, Windows {Environment.OSVersion.Version}";
        string url = IssueFormUrl + "&version=" + Uri.EscapeDataString(version);
        using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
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
}
