using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using PcTvConsoleBridge.Core.Settings;
using static PcTvConsoleBridge.Core.Localization;


namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// Theme and tray icon, with a live preview of notifications and the tray icon. Every click is applied and saved at
/// once (through <paramref name="save"/>); the preview redraws.
/// </summary>
internal sealed partial class AppearancePage : UserControl
{
    private readonly Action<AppearanceSettings> _save;
    private readonly Action<AppearanceSettings> _testNotification;
    private AppearanceSettings _a;

    public AppearancePage(AppearanceSettings current, Action<AppearanceSettings> save, Action<AppearanceSettings> testNotification)
    {
        InitializeComponent();
        _a = current;
        _save = save;
        _testNotification = testNotification;
        PreviewHeader.ShowSpaced("Preview");
        TestButton.Content = new TextBlock { Text = "Show a real notification", Style = (Style)FindResource("Body") };
        TestButton.Click += (_, _) => _testNotification(_a);
        Build();
    }

    private void Change(AppearanceSettings updated)
    {
        _a = updated;
        _save(updated);
        FocusKeeper.Around(Options, Build);
    }

    private void Build()
    {
        Options.Children.Clear();

        Section("Color mode");
        var modes = new WrapPanel();
        modes.Children.Add(ModeCard(ColorMode.OneColor, "One color", "Everything uses your accent color."));
        modes.Children.Add(ModeCard(ColorMode.PerAction, "Color per action", "Turned on, turned off, info and problems each get their own color."));
        Options.Children.Add(modes);

        bool perAction = _a.Mode == ColorMode.PerAction;
        Section(perAction ? "Info color" : "Accent color");
        Options.Children.Add(Swatches(_a.Accent, name => Change(_a with { Accent = name })));
        if (perAction)
        {
            Section("Turned on");
            Options.Children.Add(Swatches(_a.OnColor, name => Change(_a with { OnColor = name })));
            Section("Turned off");
            Options.Children.Add(Swatches(_a.OffColor, name => Change(_a with { OffColor = name })));
            Options.Children.Add(new TextBlock
            {
                Text = $"Problems are always {ThemePalette.WarningColor.ToLowerInvariant()}, so they stand out.",
                Style = (Style)FindResource("Muted"),
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 0),
            });
        }

        Section("Notification size");
        var sizes = new WrapPanel();
        foreach ((NotificationSize size, string label, string hint) in NotificationSizes.All)
        {
            bool selected = _a.NotificationSize == size;
            var content = new StackPanel { Width = 104 };
            content.Children.Add(new TextBlock
            {
                Text = "Aa", Style = (Style)FindResource("Body"), FontWeight = FontWeights.SemiBold,
                FontSize = 13 * NotificationSizes.Scale(size), Height = 36, VerticalAlignment = VerticalAlignment.Bottom,
            });
            content.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("Body"), Margin = new Thickness(0, 2, 0, 0) });
            content.Children.Add(new TextBlock { Text = hint, Style = (Style)FindResource("Muted"), FontSize = 12, Margin = new Thickness(0, 2, 0, 0) });
            sizes.Children.Add(Card(content, selected, () => Change(_a with { NotificationSize = size }), $"{label}{(selected ? ", selected" : "")}"));
        }
        Options.Children.Add(sizes);
        Options.Children.Add(new TextBlock
        {
            Text = "\u201cShow a real notification\u201d shows one with these choices.",
            Style = (Style)FindResource("Muted"), FontSize = 12, Margin = new Thickness(0, 2, 0, 0),
        });

        Section("Notification position");
        var where = new WrapPanel();
        where.Children.Add(PositionGrid());
        var screenPick = new StackPanel { Margin = new Thickness(20, 0, 0, 8), Width = 240 };
        screenPick.Children.Add(new TextBlock { Text = Tr("Screen"), Style = (Style)FindResource("Muted"), Margin = new Thickness(0, 0, 0, 6) });
        screenPick.Children.Add(new UiKit(this).Dropdown(ScreenChoices(), _a.NotificationScreen,
            v => Change(_a with { NotificationScreen = v }), "Notification screen"));
        screenPick.Children.Add(new TextBlock
        {
            Text = Tr("Click a spot on the screen. Notifications about the TV itself also show on the TV."),
            Style = (Style)FindResource("Muted"), FontSize = 12, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap,
        });
        where.Children.Add(screenPick);
        Options.Children.Add(where);

        Section("Tray icon");
        Options.Children.Add(IconChoices());

        BuildPreview();
    }

    private void BuildPreview()
    {
        Preview.Children.Clear();
        (string Title, string Body, NotifyKind Kind)[] samples =
        [
            ("TV mode on", "Games from your libraries go to the TV.", NotifyKind.On),
            ("TV mode off", "The TV left the PC input. Games and their sound stay at your desk.", NotifyKind.Off),
            ("Hotkey in use", "Alt+Shift+Z is used by another program.", NotifyKind.Warning),
        ];
        foreach ((string title, string body, NotifyKind kind) in samples)
        {
            var card = new ToastCard { Width = 300, Margin = new Thickness(0, 0, 0, 14) };
            card.Set(title, body, Theme.ToMedia(ThemePalette.For(_a, kind).Hex));
            card.StillBar(0.6);
            Preview.Children.Add(card);
        }

        // The tray icon as it will look, off and on, on a taskbar-like strip.
        (System.Drawing.Color off, System.Drawing.Color on) = TrayIcon.Colors(_a);
        var strip = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x22)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 4, 0, 0),
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(IconImage(_a.TrayIcon, false, off, 24));
        row.Children.Add(new TextBlock { Text = "TV mode off", Style = (Style)FindResource("Muted"), Margin = new Thickness(8, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(IconImage(_a.TrayIcon, true, on, 24));
        row.Children.Add(new TextBlock { Text = "on", Style = (Style)FindResource("Muted"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        strip.Child = row;
        Preview.Children.Add(strip);
    }

    private void Section(string title) =>
        Options.Children.Add(new TextBlock { Style = (Style)FindResource("Heading"), Margin = new Thickness(0, 18, 0, 10) }.ShowSpaced(Tr(title)));

    private Button ModeCard(ColorMode mode, string title, string text)
    {
        bool selected = _a.Mode == mode;
        var content = new StackPanel { Width = 170 };
        content.Children.Add(new TextBlock { Text = Tr(title), Style = (Style)FindResource("Body"), FontWeight = FontWeights.SemiBold });
        content.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("Muted"), FontSize = 12, Margin = new Thickness(0, 4, 0, 0) });
        return Card(content, selected, () => Change(_a with { Mode = mode }), $"{title}{(selected ? ", selected" : "")}");
    }

    private WrapPanel Swatches(string selectedName, Action<string> pick)
    {
        var panel = new WrapPanel();
        foreach (ThemeColor c in ThemePalette.Colors)
        {
            bool selected = string.Equals(c.Name, selectedName, StringComparison.OrdinalIgnoreCase);
            var dot = new Ellipse { Width = 24, Height = 24, Fill = new SolidColorBrush(Theme.ToMedia(c.Hex)), HorizontalAlignment = HorizontalAlignment.Center };
            var ring = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(2),
                BorderBrush = selected ? (Brush)FindResource("TextBrush") : Brushes.Transparent,
                Child = dot,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var stack = new StackPanel { Width = 58 };   // "Lavender" at 12 px
            stack.Children.Add(ring);
            stack.Children.Add(new TextBlock
            {
                Text = c.Name,
                Style = (Style)FindResource("Muted"),
                FontSize = 12,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = selected ? (Brush)FindResource("TextBrush") : (Brush)FindResource("MutedTextBrush"),
            });
            var b = new Button { Content = stack, Style = (Style)FindResource("MenuRow"), Padding = new Thickness(0, 6, 0, 6), Margin = new Thickness(0, 0, 0, 2), ToolTip = c.Name };
            AutomationName(b, $"{c.Name}{(selected ? ", selected" : "")}");
            b.Click += (_, _) => pick(c.Name);
            panel.Children.Add(b);
        }
        return panel;
    }

    /// <summary>A small screen with the 8 spots around its edge; the chosen one is lit.</summary>
    private Border PositionGrid()
    {
        var grid = new Grid { Width = 216, Height = 126 };
        for (int i = 0; i < 3; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition());
        }
        NotificationPosition[] spots = Enum.GetValues<NotificationPosition>();
        int[] cells = [0, 1, 2, 3, 5, 6, 7, 8];   // the middle cell (4) is the screen itself
        for (int k = 0; k < spots.Length; k++)
        {
            NotificationPosition spot = spots[k];
            bool selected = _a.NotificationPosition == spot;
            var chip = new Border
            {
                Width = 44, Height = 18, CornerRadius = new CornerRadius(3),
                Background = selected ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("TrackBrush"),
                BorderThickness = new Thickness(1),
                BorderBrush = selected ? (Brush)FindResource("AccentBrush") : new SolidColorBrush(Color.FromArgb(0x40, 0xF2, 0xF2, 0xF7)),
            };
            var b = new Button
            {
                Content = chip, Style = (Style)FindResource("MenuRow"), Padding = new Thickness(4),
                HorizontalAlignment = (cells[k] % 3) switch { 0 => HorizontalAlignment.Left, 1 => HorizontalAlignment.Center, _ => HorizontalAlignment.Right },
                VerticalAlignment = (cells[k] / 3) switch { 0 => VerticalAlignment.Top, 1 => VerticalAlignment.Center, _ => VerticalAlignment.Bottom },
                ToolTip = Tr(SpotName(spot)),
            };
            AutomationName(b, $"{SpotName(spot)}{(selected ? ", selected" : "")}");
            b.Click += (_, _) => Change(_a with { NotificationPosition = spot });
            Grid.SetColumn(b, cells[k] % 3);
            Grid.SetRow(b, cells[k] / 3);
            grid.Children.Add(b);
        }
        return new Border
        {
            Child = grid, Padding = new Thickness(4), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5),
            BorderBrush = (Brush)FindResource("MutedTextBrush"), Background = new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x18)),
        };
    }

    private static string SpotName(NotificationPosition p) => p switch
    {
        NotificationPosition.TopLeft => "Top left",
        NotificationPosition.Top => "Top",
        NotificationPosition.TopRight => "Top right",
        NotificationPosition.Left => "Left",
        NotificationPosition.Right => "Right",
        NotificationPosition.BottomLeft => "Bottom left",
        NotificationPosition.Bottom => "Bottom",
        _ => "Bottom right",
    };

    private static List<(string Value, string Label, bool Enabled)> ScreenChoices()
    {
        var list = new List<(string, string, bool)> { ("", "Desk screen", true), (NotificationPlacement.FollowMouse, "Screen with the mouse", true) };
        foreach (Platform.Screens.ScreenDetails s in Platform.Screens.ScreenReader.Read().Screens)
        {
            list.Add((s.Screen.HardwareId, $"{s.Screen.HardwareId} · {s.Screen.Bounds.Width}×{s.Screen.Bounds.Height}", true));
        }
        return list;
    }

    private WrapPanel IconChoices()
    {
        (System.Drawing.Color off, System.Drawing.Color on) = TrayIcon.Colors(_a);
        var panel = new WrapPanel();
        foreach ((string name, string description) in TrayIcons.All)
        {
            bool selected = string.Equals(name, _a.TrayIcon, StringComparison.OrdinalIgnoreCase);
            var pair = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            pair.Children.Add(IconImage(name, false, off, 28));
            pair.Children.Add(new Border { Width = 8 });
            pair.Children.Add(IconImage(name, true, on, 28));
            var stack = new StackPanel { Width = 88 };
            stack.Children.Add(pair);
            stack.Children.Add(new TextBlock { Text = name, Style = (Style)FindResource("Muted"), FontSize = 12, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
            Button b = Card(stack, selected, () => Change(_a with { TrayIcon = name }), $"{name}: {description}{(selected ? ", selected" : "")}");
            b.ToolTip = description;
            panel.Children.Add(b);
        }
        return panel;
    }

    /// <summary>A choice tile; the selected one is framed in the accent color.</summary>
    private Button Card(UIElement content, bool selected, Action onClick, string name)
    {
        var frame = new Border
        {
            Child = content,
            Padding = new Thickness(12, 10, 12, 10),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = selected ? (Brush)FindResource("AccentBrush") : (Brush)FindResource("CardBorderBrush"),
        };
        var b = new Button { Content = frame, Style = (Style)FindResource("MenuRow"), Margin = new Thickness(0, 0, 8, 8) };
        AutomationName(b, name);
        b.Click += (_, _) => onClick();
        return b;
    }

    private static Image IconImage(string style, bool on, System.Drawing.Color color, int size)
    {
        using System.Drawing.Bitmap bmp = TrayIconArt.Draw(style, on, color, size * 2);
        return new Image { Source = TrayIconArt.ToImage(bmp), Width = size, Height = size };
    }

    private const string Selected = ", selected";

    private static void AutomationName(DependencyObject o, string name) =>
        UiKit.NameWithState(o, name.Replace(Selected, "", StringComparison.Ordinal), name.EndsWith(Selected, StringComparison.Ordinal) ? Selected : "");
}
