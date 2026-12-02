using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static PcTvConsoleBridge.Core.Localization;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>One page of the settings window: its name, the setting prefixes whose problems it shows, and how to build it.</summary>
internal sealed record SettingsPage(string Name, string[] ProblemPrefixes, Func<UIElement> Create);

/// <summary>
/// The settings window in the loading-screen style. All pages edit one shared draft; valid changes are saved and
/// applied about half a second after the last edit, problems are listed above the page and nothing invalid is saved.
/// </summary>
internal sealed partial class SettingsWindow : Window
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(600);
    private readonly IReadOnlyList<SettingsPage> _pages;
    private readonly SettingsDraft _draft;
    private readonly Func<Core.Settings.AppSettings, bool> _save;
    private readonly DispatcherTimer _saveTimer;
    private string _current = "";

    public SettingsWindow(IReadOnlyList<SettingsPage> pages, string startPage, SettingsDraft draft, Func<Core.Settings.AppSettings, bool> save)
    {
        InitializeComponent();
        _pages = pages;
        _draft = draft;
        _save = save;
        _saveTimer = new DispatcherTimer { Interval = SaveDelay };
        _saveTimer.Tick += (_, _) => SaveNow();
        _draft.Changed += (_, _) =>
        {
            SaveState.Text = "Changes not saved yet…";
            ShowProblems();
            _saveTimer.Stop();
            _saveTimer.Start();
        };
        Header.Text = Text.Spaced("Settings");
        CloseButton.Click += (_, _) => Close();
        Closing += (_, _) => SaveNow();
        TitleBar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
        Loaded += (_, _) => Scroll.MaxHeight = SystemParameters.WorkArea.Height * 0.85 - 90;
        ShowPage(startPage);
    }

    /// <summary>Switches to a page (by name).</summary>
    public void ShowPage(string page)
    {
        SettingsPage p = _pages.FirstOrDefault(x => x.Name == page) ?? _pages[0];
        _current = p.Name;
        UIElement content = p.Create();
        (content as Pages.SettingsPageBase)?.EnsureBuilt();
        PageHost.Content = content;
        Scroll.ScrollToTop();
        ShowProblems();
        BuildNav();
    }

    private void SaveNow()
    {
        _saveTimer.Stop();
        if (_draft.Problems.Count > 0)
        {
            SaveState.Text = "Not saved: see the problems listed";
            return;
        }
        SaveState.Text = _save(_draft.Current) ? "Saved" : "Couldn't save";
    }

    private void ShowProblems()
    {
        SettingsPage p = _pages.First(x => x.Name == _current);
        ProblemHost.Content = new UiKit(this).Problems(_draft.ProblemsFor(p.ProblemPrefixes));
        BuildNav();
    }

    private void BuildNav()
    {
        Nav.Children.Clear();
        foreach (SettingsPage p in _pages)
        {
            bool on = p.Name == _current;
            bool problem = _draft.ProblemsFor(p.ProblemPrefixes).Count > 0;
            var label = new Grid();
            label.Children.Add(new Border
            {
                Width = 3,
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = on ? (Brush)FindResource("AccentBrush") : Brushes.Transparent,
            });
            label.Children.Add(new TextBlock
            {
                Text = Tr(p.Name) + (problem ? "  •" : ""),
                Style = (Style)FindResource("Body"),
                Margin = new Thickness(14, 0, 0, 0),
                Foreground = on ? (Brush)FindResource("TextBrush") : (Brush)FindResource("MutedTextBrush"),
            });
            var b = new Button { Content = label, Style = (Style)FindResource("MenuRow"), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            System.Windows.Automation.AutomationProperties.SetName(b, p.Name + (on ? ", selected" : "") + (problem ? ", has problems" : ""));
            b.Click += (_, _) => ShowPage(p.Name);
            Nav.Children.Add(b);
        }
    }
}
