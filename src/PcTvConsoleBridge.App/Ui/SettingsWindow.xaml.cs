using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>One page of the settings window.</summary>
internal sealed record SettingsPage(string Name, Func<UIElement> Create);

/// <summary>
/// The settings window in the loading-screen style. Pages are created when chosen (fresh from the current settings).
/// More pages join in phase 5 (TV, Sound, Games, Console home, Controller, General).
/// </summary>
internal sealed partial class SettingsWindow : Window
{
    private readonly IReadOnlyList<SettingsPage> _pages;
    private string _current = "";

    public SettingsWindow(IReadOnlyList<SettingsPage> pages, string startPage)
    {
        InitializeComponent();
        _pages = pages;
        Header.Text = Text.Spaced("Settings");
        CloseButton.Click += (_, _) => Close();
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
        PageHost.Content = p.Create();
        Scroll.ScrollToTop();
        BuildNav();
    }

    private void BuildNav()
    {
        Nav.Children.Clear();
        foreach (SettingsPage p in _pages)
        {
            bool on = p.Name == _current;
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
                Text = p.Name,
                Style = (Style)FindResource("Body"),
                Margin = new Thickness(14, 0, 0, 0),
                Foreground = on ? (Brush)FindResource("TextBrush") : (Brush)FindResource("MutedTextBrush"),
            });
            var b = new Button { Content = label, Style = (Style)FindResource("MenuRow"), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            System.Windows.Automation.AutomationProperties.SetName(b, p.Name + (on ? ", selected" : ""));
            b.Click += (_, _) => ShowPage(p.Name);
            Nav.Children.Add(b);
        }
        Nav.Children.Add(new TextBlock
        {
            Text = "More settings (TV, sound, games, console home) come in a later version.",
            Style = (Style)FindResource("Muted"),
            FontSize = 11,
            Margin = new Thickness(12, 16, 0, 0),
        });
    }
}
