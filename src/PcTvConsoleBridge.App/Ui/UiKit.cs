using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using static PcTvConsoleBridge.Core.Localization;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// The building blocks of every settings page, in the loading-screen style: cards, labelled rows, choice rows,
/// switches, text fields, list editors and notes. Pages are built from these, so they all look and behave the same.
/// </summary>
internal sealed class UiKit(FrameworkElement owner)
{
    public const double LabelWidth = 150;

    /// <summary>What a screen reader says ("Notifications: on"), and an ID without the state: the control is found again
    /// by it after the page was built anew (<see cref="FocusKeeper"/>).</summary>
    public static void NameWithState(DependencyObject control, string name, string state)
    {
        System.Windows.Automation.AutomationProperties.SetName(control, name + state);
        System.Windows.Automation.AutomationProperties.SetAutomationId(control, name);
    }

    private T Res<T>(string key) => (T)owner.FindResource(key);

    public Brush Brush(string key) => Res<Brush>(key);

    public TextBlock Muted(string text, double size = 11, Thickness? margin = null) =>
        new() { Text = Tr(text), Style = Res<Style>("Muted"), FontSize = size, Margin = margin ?? new Thickness(0, 4, 0, 0) };

    public TextBlock Body(string text, bool bold = false) =>
        new() { Text = Tr(text), Style = Res<Style>("Body"), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };

    /// <summary>A framed group with a title and an optional description.</summary>
    public Border Card(string title, string? description, params UIElement[] children)
    {
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = Tr(title), Style = Res<Style>("Body"), FontWeight = FontWeights.SemiBold, FontSize = 14 });
        if (description is not null)
        {
            body.Children.Add(Muted(description, 12, new Thickness(0, 4, 0, 8)));
        }
        foreach (UIElement c in children)
        {
            body.Children.Add(c);
        }
        return new Border
        {
            Child = body,
            Padding = new Thickness(18, 14, 18, 14),
            Margin = new Thickness(0, 12, 0, 0),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = Brush("CardBorderBrush"),
            Background = Brush("CardFillBrush"),
        };
    }

    /// <summary>A small upper-case label that starts a group of rows inside a long card (with a thin line above it,
    /// except for the first group).</summary>
    public Border Group(string label, bool first = false) => new()
    {
        BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0),
        BorderBrush = Brush("TrackBrush"),
        Margin = new Thickness(0, first ? 6 : 14, 0, 0),
        Padding = new Thickness(0, first ? 0 : 10, 0, 0),
        Child = new TextBlock { Style = Res<Style>("Heading"), FontSize = 12 }.ShowSpaced(Tr(label)),
    };

    /// <summary>A label on the left, anything on the right.</summary>
    public Grid Row(string label, UIElement content, string? hint = null)
    {
        var grid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(LabelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var labelText = new TextBlock { Text = Tr(label), Style = Res<Style>("Muted"), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 10, 0) };
        grid.Children.Add(labelText);
        var right = new StackPanel();
        right.Children.Add(content);
        // Screen readers: the field is announced with its label and its hint.
        if (content is TextBox or Grid or ComboBox)
        {
            System.Windows.Automation.AutomationProperties.SetLabeledBy(content is Grid g && g.Children.Count > 0 && g.Children[0] is TextBox inner ? inner : content, labelText);
        }
        if (hint is not null)
        {
            right.Children.Add(Muted(hint));
            System.Windows.Automation.AutomationProperties.SetHelpText(content, hint);
        }
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return grid;
    }

    /// <summary>Choices side by side; the chosen one framed in the accent color.</summary>
    public WrapPanel Choices<T>(IEnumerable<(T Value, string Label, bool Enabled)> choices, T selected, Action<T> pick, string name)
    {
        var row = new WrapPanel();
        foreach ((T value, string label, bool enabled) in choices)
        {
            bool on = EqualityComparer<T>.Default.Equals(value, selected);
            var b = new Button
            {
                Style = Res<Style>("MenuRow"),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 6, 6),
                IsEnabled = enabled,
                Content = new Border
                {
                    Padding = new Thickness(12, 6, 12, 6),
                    CornerRadius = new CornerRadius(6),
                    BorderThickness = new Thickness(1),
                    BorderBrush = on ? Brush("AccentBrush") : Brush("CardBorderBrush"),
                    Child = new TextBlock { Text = Tr(label), Style = Res<Style>("Body"), Foreground = on ? Brush("TextBrush") : Brush("MutedTextBrush") },
                },
            };
            NameWithState(b, $"{name}: {label}", on ? ", selected" : "");
            b.Click += (_, _) => pick(value);
            row.Children.Add(b);
        }
        return row;
    }

    /// <summary>An on/off line: the text on the left, a switch with a knob and the word On/Off on the right. The whole
    /// line is clickable.</summary>
    public Button Switch(string label, string? hint, bool on, Action<bool> set)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(new TextBlock { Text = Tr(label), Style = Res<Style>("Body"), TextWrapping = TextWrapping.Wrap });
        if (hint is not null)
        {
            left.Children.Add(Muted(hint, 12, new Thickness(0, 2, 0, 0)));
        }
        grid.Children.Add(left);
        UIElement toggle = SwitchGraphic(on);
        Grid.SetColumn(toggle, 1);
        grid.Children.Add(toggle);
        var b = new Button { Content = grid, Style = Res<Style>("MenuRow"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(-12, 4, 0, 0) };
        NameWithState(b, label, on ? ": on" : ": off");
        if (hint is not null)
        {
            System.Windows.Automation.AutomationProperties.SetHelpText(b, hint);
        }
        b.Click += (_, _) => set(!on);
        return b;
    }

    /// <summary>"On ●━" / "Off ━●": a 40×22 pill with a round knob, filled with the on color (and glowing) when on.</summary>
    public StackPanel SwitchGraphic(bool on)
    {
        var knob = new Border
        {
            Width = 16, Height = 16, CornerRadius = new CornerRadius(8),
            HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Margin = new Thickness(3, 0, 3, 0),
            Background = on ? Brush("BackgroundBrush") : Brush("MutedTextBrush"),
        };
        var pill = new Border
        {
            Width = 40, Height = 22, CornerRadius = new CornerRadius(11),
            BorderThickness = new Thickness(on ? 0 : 1.5),
            BorderBrush = Brush("MutedTextBrush"),
            Background = on ? Brush("OnBrush") : Brushes.Transparent,
            Child = knob,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (on)
        {
            pill.Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 0, Color = Res<Color>("OnColor"), Opacity = 0.45 };
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new TextBlock
        {
            Text = Tr(on ? "On" : "Off"), Style = Res<Style>("Body"), FontSize = 12, Width = 30, TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
            Foreground = on ? Brush("TextBrush") : Brush("MutedTextBrush"),
        });
        row.Children.Add(pill);
        return row;
    }

    /// <summary>A check box (square with a tick in the on color) for options in a table row.</summary>
    public Button Check(bool on, Action<bool> set, string name, string? tooltip = null)
    {
        var box = new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(on ? 0 : 1.5),
            BorderBrush = Brush("MutedTextBrush"),
            Background = on ? Brush("OnBrush") : Brushes.Transparent,
            Child = on ? new TextBlock
            {
                Text = "✓", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = Brush("BackgroundBrush"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            } : null,
        };
        var b = new Button
        {
            Content = box, Style = Res<Style>("MenuRow"), Padding = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, ToolTip = tooltip is null ? null : Tr(tooltip),
        };
        NameWithState(b, name, on ? ", on" : ", off");
        b.Click += (_, _) => set(!on);
        return b;
    }

    /// <summary>A dropdown for longer lists (screens, sound outputs, TV inputs): the chosen one shows in the box.</summary>
    public ComboBox Dropdown<T>(IEnumerable<(T Value, string Label, bool Enabled)> choices, T selected, Action<T> pick, string name,
        double width = double.NaN)
    {
        var box = new ComboBox
        {
            Style = Res<Style>("Dropdown"),
            Width = width,
            HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
        };
        foreach ((T value, string label, bool enabled) in choices)
        {
            var item = new ComboBoxItem { Content = Tr(label), Tag = value, IsEnabled = enabled };
            box.Items.Add(item);
            if (EqualityComparer<T>.Default.Equals(value, selected))
            {
                box.SelectedItem = item;
            }
        }
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is ComboBoxItem { Tag: T v } && !EqualityComparer<T>.Default.Equals(v, selected))
            {
                // After the list has closed: picking rebuilds the page, which removes this box.
                box.Dispatcher.BeginInvoke(() => pick(v));
            }
        };
        return box;
    }

    /// <summary>A text field that reports every change (the window saves valid settings shortly after typing stops).</summary>
    public TextBox Field(string value, Action<string> changed, string name, double width = double.NaN)
    {
        var t = new TextBox
        {
            Text = value,
            Style = Res<Style>("Field"),
            Width = width,
            HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
        };
        System.Windows.Automation.AutomationProperties.SetName(t, name);
        t.TextChanged += (_, _) => changed(t.Text.Trim());
        return t;
    }

    public Button SmallButton(string text, Action click, bool enabled = true)
    {
        var b = new Button { Content = Body(text), Style = Res<Style>("SmallButton"), IsEnabled = enabled, Margin = new Thickness(8, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(b, text);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A field with buttons on its right (Browse…, Find, Test…).</summary>
    public static Grid FieldWithButtons(TextBox field, params Button[] buttons)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(field);
        int col = 1;
        foreach (Button b in buttons)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(b, col++);
            g.Children.Add(b);
        }
        return g;
    }

    /// <summary>An editable list of short texts (program names, folders): remove with ✕, add with the field below.</summary>
    public StackPanel ListEditor(IReadOnlyList<string> items, Action<IReadOnlyList<string>> changed, string addHint,
        Func<string?>? pickToAdd = null, Func<string, string?>? check = null)
    {
        var panel = new StackPanel();
        foreach (string item in items)
        {
            var g = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = item, Style = Res<Style>("Body"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            var remove = new Button { Content = Muted("✕", 12, new Thickness(0)), Style = Res<Style>("MenuRow"), Padding = new Thickness(8, 2, 8, 2) };
            System.Windows.Automation.AutomationProperties.SetName(remove, "Remove " + item);
            string captured = item;
            remove.Click += (_, _) => changed([.. items.Where(i => i != captured)]);
            Grid.SetColumn(remove, 1);
            g.Children.Add(remove);
            panel.Children.Add(g);
        }
        var input = new TextBox { Style = Res<Style>("Field") };
        System.Windows.Automation.AutomationProperties.SetName(input, addHint);
        var error = Muted("", 12);
        void Add(string? text)
        {
            text = text?.Trim();
            if (string.IsNullOrEmpty(text) || items.Contains(text, StringComparer.OrdinalIgnoreCase))
            {
                return;
            }
            if (check?.Invoke(text) is string problem)
            {
                error.Text = problem;
                return;
            }
            changed([.. items, text]);
        }
        input.KeyDown += (_, k) =>
        {
            if (k.Key == System.Windows.Input.Key.Enter)
            {
                Add(input.Text);
            }
        };
        var buttons = new List<Button> { SmallButton("Add", () => Add(input.Text)) };
        if (pickToAdd is not null)
        {
            buttons.Add(SmallButton("Browse…", () => Add(pickToAdd())));
        }
        var addRow = FieldWithButtons(input, [.. buttons]);
        addRow.Margin = new Thickness(0, 6, 0, 0);
        panel.Children.Add(addRow);
        panel.Children.Add(Muted(addHint));
        panel.Children.Add(error);
        return panel;
    }

    /// <summary>Problems with this page's settings, shown above it (nothing is saved while there are any).</summary>
    public Border? Problems(IReadOnlyList<string> problems)
    {
        if (problems.Count == 0)
        {
            return null;
        }
        var list = new StackPanel();
        list.Children.Add(new TextBlock { Text = "Not saved yet:", Style = Res<Style>("Body"), FontWeight = FontWeights.SemiBold });
        foreach (string p in problems)
        {
            string text = p[(p.IndexOf(':', StringComparison.Ordinal) + 1)..].Trim();
            list.Children.Add(Muted("• " + (text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text), 12));
        }
        return new Border
        {
            Child = list,
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 4, 0, 4),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Theme.ToMedia(Core.Settings.ThemePalette.Find(Core.Settings.ThemePalette.WarningColor)!.Hex)),
        };
    }

    public static string? PickExe(string title, string? current)
    {
        var d = new Microsoft.Win32.OpenFileDialog
        {
            Title = title,
            Filter = "Programs (*.exe)|*.exe",
            CheckFileExists = true,
            InitialDirectory = current is { Length: > 0 } && System.IO.Path.GetDirectoryName(current) is string dir && System.IO.Directory.Exists(dir) ? dir : "",
        };
        return d.ShowDialog() == true ? d.FileName : null;
    }

    public static string? PickFolder(string title)
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return d.ShowDialog() == true ? d.FolderName : null;
    }
}
