using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static PcTvConsoleBridge.Core.Localization;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>One page of the settings window: its name, the setting prefixes whose problems it shows, and how to build it.
/// <paramref name="AtBottom"/> pages are listed apart, at the bottom of the page list (Report a bug).</summary>
internal sealed record SettingsPage(string Name, string[] ProblemPrefixes, Func<UIElement> Create, bool AtBottom = false);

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
    private readonly Action<string>? _pageShowing;

    /// <param name="pageShowing">Told the page's name just before a page is built (the TV page needs the TV connected
    /// to list it).</param>
    public SettingsWindow(IReadOnlyList<SettingsPage> pages, string startPage, SettingsDraft draft, Func<Core.Settings.AppSettings, bool> save,
        Action<string>? pageShowing = null)
    {
        InitializeComponent();
        _pageShowing = pageShowing;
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
        Header.ShowSpaced("Settings");
        CloseButton.Click += (_, _) => Close();
        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaxButton.Click += (_, _) => ToggleMaximize();
        StateChanged += (_, _) => ShowState();
        Closing += (_, _) => SaveNow();
        TitleBar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
            }
            else if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        };
        SourceInitialized += (_, _) => MaximizedWindow.KeepInWorkArea(this);
        SetUpSearch();
        SearchHint.Text = Tr("Search settings") + "  (Ctrl+F)";
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
        // Same size on every page; smaller only when the screen is.
        Height = Math.Min(Height, SystemParameters.WorkArea.Height * 0.92);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width * 0.95);
        ShowPage(startPage);
    }

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    /// <summary>Maximised: no shadow margin or rounded corners; the button shows "restore".</summary>
    private void ShowState()
    {
        bool max = WindowState == WindowState.Maximized;
        Frame.Margin = new Thickness(max ? 0 : 16);
        Frame.CornerRadius = new CornerRadius(max ? 0 : 10);
        MaxButton.Content = max ? "❐" : "□";
        string name = max ? "Restore" : "Maximise";
        MaxButton.ToolTip = Tr(name);
        System.Windows.Automation.AutomationProperties.SetName(MaxButton, name);
    }

    /// <summary>Switches to a page (by name).</summary>
    public void ShowPage(string page)
    {
        if (Searching)
        {
            SearchBox.Text = "";   // leaves search mode first
        }
        SettingsPage p = _pages.FirstOrDefault(x => x.Name == page) ?? _pages[0];
        _current = p.Name;
        _pageShowing?.Invoke(p.Name);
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

    private void BuildNav() => FocusKeeper.Around((FrameworkElement)Nav.Parent, FillNav);

    private void FillNav()
    {
        Nav.Children.Clear();
        NavBottom.Children.Clear();
        foreach (SettingsPage p in _pages)
        {
            bool on = p.Name == _current && !Searching;
            int hits = HitCount(p);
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
                Text = Tr(p.Name) + (problem ? "  •" : "") + (hits > 0 ? $"  ({hits})" : ""),
                Style = (Style)FindResource("Body"),
                FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal,
                Margin = new Thickness(14, 0, 0, 0),
                Foreground = on ? (Brush)FindResource("TextBrush") : (Brush)FindResource("MutedTextBrush"),
            });
            var b = new Button { Content = label, Style = (Style)FindResource("MenuRow"), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            UiKit.NameWithState(b, p.Name, (on ? ", selected" : "") + (problem ? ", has problems" : ""));
            b.Click += (_, _) =>
            {
                if (Searching)
                {
                    OpenPageFromSearch(p.Name);
                }
                else
                {
                    ShowPage(p.Name);
                }
            };
            if (p.AtBottom)
            {
                if (NavBottom.Children.Count == 0)
                {
                    NavBottom.Children.Add(new Border { Style = (Style)FindResource("Divider") });
                }
                NavBottom.Children.Add(b);
            }
            else
            {
                Nav.Children.Add(b);
            }
        }
    }
}
