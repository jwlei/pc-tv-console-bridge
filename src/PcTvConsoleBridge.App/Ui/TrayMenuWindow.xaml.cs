using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static PcTvConsoleBridge.Core.Localization;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>One line of the tray menu: an action, or an on/off switch when <see cref="IsOn"/> is set.</summary>
internal sealed record MenuEntry(string Label, Action OnClick, bool? IsOn = null, string? Hint = null, bool Enabled = true)
{
    public static readonly MenuEntry Divider = new("-", () => { });
}

/// <summary>The tray menu, drawn in the loading-screen style. Closes when it loses focus or on Escape.</summary>
internal sealed partial class TrayMenuWindow : Window
{
    private bool _closing;

    public TrayMenuWindow(string status, IReadOnlyList<MenuEntry> entries)
    {
        InitializeComponent();
        Header.Text = Text.Spaced("PC-TV Console Bridge");
        Status.Text = status;
        foreach (MenuEntry e in entries)
        {
            Items.Children.Add(ReferenceEquals(e, MenuEntry.Divider) ?new Border { Style = (Style)FindResource("Divider") } : Row(e));
        }
        Deactivated += (_, _) => CloseOnce();
        KeyDown += (_, k) =>
        {
            if (k.Key == Key.Escape)
            {
                CloseOnce();
            }
        };
        Loaded += (_, _) =>
        {
            WindowPlacement.PlaceAboveCursor(this);
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, new Duration(TimeSpan.FromMilliseconds(120))));
            Activate();
            (Items.Children.OfType<Button>().FirstOrDefault())?.Focus();
        };
    }

    private Button Row(MenuEntry e)
    {
        var label = new TextBlock { Text = Tr(e.Label), Style = (Style)FindResource("Body"), TextWrapping = TextWrapping.NoWrap };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel();
        left.Children.Add(label);
        if (e.Hint is not null)
        {
            left.Children.Add(new TextBlock { Text = e.Hint, Style = (Style)FindResource("Muted"), FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
        }
        grid.Children.Add(left);
        if (e.IsOn is bool on)
        {
            var track = new Border { Style = (Style)FindResource("Switch"), Margin = new Thickness(16, 0, 0, 0) };
            if (on)
            {
                track.Background = (Brush)FindResource("OnBrush");
                track.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 10, ShadowDepth = 0, Color = (Color)FindResource("OnColor"), Opacity = 0.55,
                };
            }
            Grid.SetColumn(track, 1);
            grid.Children.Add(track);
        }
        var button = new Button
        {
            Content = grid,
            Style = (Style)FindResource("MenuRow"),
            IsEnabled = e.Enabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        System.Windows.Automation.AutomationProperties.SetName(button,
            e.IsOn is bool state ? $"{e.Label}: {(state ? "on" : "off")}" : e.Label);
        button.Click += (_, _) =>
        {
            CloseOnce();
            e.OnClick();
        };
        return button;
    }

    private void CloseOnce()
    {
        if (_closing)
        {
            return;
        }
        _closing = true;
        Close();
    }
}
