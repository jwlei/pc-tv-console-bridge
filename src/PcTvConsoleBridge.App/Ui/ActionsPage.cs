using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// Settings → Actions: for every trigger (TV switches to the PC, Xbox button…), what happens. Built from
/// <see cref="TriggerInfo.All"/> and <see cref="TriggerChoices"/>, so new triggers and choices appear by themselves.
/// Only triggers the user's TV detection can notice are editable; the console-home row uses the user's own console
/// home (Playnite, Steam Big Picture…) and is hidden when none is set up. Every click is saved at once.
/// </summary>
internal sealed class ActionsPage : UserControl
{
    private readonly TvDetection _detection;
    private readonly string? _homeName;
    private readonly Action<ActionSettings> _save;
    private readonly Action<bool, bool> _saveScreens;
    private readonly StackPanel _root = new();
    private ActionSettings _actions;
    private bool _screenOnStart, _screenOnReturn;

    public ActionsPage(ActionSettings current, TvDetection detection, string? homeName, Action<ActionSettings> save,
        bool loadingScreenOnStart = true, bool loadingScreenOnReturn = true, Action<bool, bool>? saveLoadingScreens = null)
    {
        _actions = current;
        _screenOnStart = loadingScreenOnStart;
        _screenOnReturn = loadingScreenOnReturn;
        _saveScreens = saveLoadingScreens ?? ((_, _) => { });
        _detection = detection;
        _homeName = homeName;
        _save = save;
        Content = _root;
        Build();
    }

    private void Change(ActionTrigger t, TriggerActions a)
    {
        _actions = _actions.With(t, a);
        _save(_actions);
        Build();
    }

    private void Build()
    {
        _root.Children.Clear();
        _root.Children.Add(Muted("Choose what happens for each of these. Changes are saved straight away.", 0, 0, 4));
        foreach (TriggerInfo info in TriggerInfo.All)
        {
            _root.Children.Add(TriggerCard(info));
        }
        if (_homeName is not null)
        {
            _root.Children.Add(LoadingScreensCard(_homeName));
        }
        var reset = new Button
        {
            Content = new TextBlock { Text = "Reset all actions to the defaults", Style = Res<Style>("Body") },
            Style = Res<Style>("MenuRow"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 10, 0, 0),
        };
        reset.Click += (_, _) =>
        {
            _actions = new ActionSettings();
            _save(_actions);
            Build();
        };
        _root.Children.Add(reset);
    }

    private Border TriggerCard(TriggerInfo info)
    {
        ActionTrigger t = info.Trigger;
        TriggerActions a = _actions.For(t);
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = info.Title, Style = Res<Style>("Body"), FontWeight = FontWeights.SemiBold, FontSize = 14 });
        body.Children.Add(Muted(info.Description, 0, 4, 10));

        if (!info.AvailableWith(_detection))
        {
            body.Children.Add(Muted($"Not available with {DetectionName(_detection)} — the app can't notice this.", 0, 0, 0));
            body.Opacity = 0.55;
        }
        else
        {
            body.Children.Add(ChoiceRow("TV mode", TriggerChoices.TvMode(t), a.TvMode, TvModeLabel,
                v => Change(t, a with { TvMode = v })));

            if (_homeName is null)
            {
                body.Children.Add(Muted("No console home is set up, so there's nothing to open or close.", 130, 8, 0));
            }
            else
            {
                body.Children.Add(ChoiceRow(_homeName, TriggerChoices.Home(t), a.Home, HomeLabel,
                    v => Change(t, a with { Home = v })));
                if (a.Home == HomeAction.Open)
                {
                    body.Children.Add(SwitchRow("Only with a controller connected", "So watching a movie isn't interrupted.",
                        a.OnlyWithController, v => Change(t, a with { OnlyWithController = v })));
                    body.Children.Add(SwitchRow("Never over a running game", null,
                        a.NotOverGame, v => Change(t, a with { NotOverGame = v })));
                }
                else if (a.Home == HomeAction.CloseToBackground)
                {
                    body.Children.Add(Muted("Never while a game runs (its playtime is still being counted).", 130, 6, 0));
                }
            }

            if (TriggerChoices.IsXbox(t))
            {
                body.Children.Add(SwitchRow("Only when the TV is on", "With the TV off, the button does nothing.",
                    a.OnlyWhenTvOn, v => Change(t, a with { OnlyWhenTvOn = v })));
            }

            body.Children.Add(ChoiceRow("Mouse lock", [MouseLockAction.NoChange, MouseLockAction.Lock, MouseLockAction.Unlock],
                a.MouseLock, MouseLabel, v => Change(t, a with { MouseLock = v })));
        }

        return new Border
        {
            Child = body,
            Padding = new Thickness(18, 14, 18, 14),
            Margin = new Thickness(0, 12, 0, 0),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = Res<Brush>("TrackBrush"),
        };
    }

    /// <summary>The loading screens on the TV: while the console home starts, and between quitting a game and the
    /// console home being back in front (instead of the bare desktop).</summary>
    private Border LoadingScreensCard(string home)
    {
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = "Loading screens on the TV", Style = Res<Style>("Body"), FontWeight = FontWeights.SemiBold, FontSize = 14 });
        body.Children.Add(Muted("A calm \"Let's play\" screen instead of the bare desktop.", 0, 4, 6));
        void Save()
        {
            _saveScreens(_screenOnStart, _screenOnReturn);
            Build();
        }
        Button start = SwitchRow($"While {home} starts", null, _screenOnStart, v => { _screenOnStart = v; Save(); });
        Button back = SwitchRow($"When you quit a game and go back to {home}", null, _screenOnReturn, v => { _screenOnReturn = v; Save(); });
        start.Margin = back.Margin = new Thickness(0, 4, 0, 0);
        body.Children.Add(start);
        body.Children.Add(back);
        return new Border
        {
            Child = body,
            Padding = new Thickness(18, 14, 18, 14),
            Margin = new Thickness(0, 12, 0, 0),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = Res<Brush>("TrackBrush"),
        };
    }

    /// <summary>A label and a row of choices; the chosen one is framed in the accent color.</summary>
    private Grid ChoiceRow<T>(string label, IReadOnlyList<T> choices, T selected, Func<T, string> text, Action<T> pick)
        where T : struct, Enum
    {
        var grid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock { Text = label, Style = Res<Style>("Muted"), VerticalAlignment = VerticalAlignment.Center });
        var row = new WrapPanel();
        foreach (T choice in choices)
        {
            bool on = EqualityComparer<T>.Default.Equals(choice, selected);
            var b = new Button
            {
                Style = Res<Style>("MenuRow"),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 6, 0),
                Content = new Border
                {
                    Padding = new Thickness(12, 6, 12, 6),
                    CornerRadius = new CornerRadius(6),
                    BorderThickness = new Thickness(1),
                    BorderBrush = on ? Res<Brush>("AccentBrush") : Res<Brush>("TrackBrush"),
                    Child = new TextBlock
                    {
                        Text = text(choice),
                        Style = Res<Style>("Body"),
                        Foreground = on ? Res<Brush>("TextBrush") : Res<Brush>("MutedTextBrush"),
                    },
                },
            };
            System.Windows.Automation.AutomationProperties.SetName(b, $"{label}: {text(choice)}{(on ? ", selected" : "")}");
            b.Click += (_, _) => pick(choice);
            row.Children.Add(b);
        }
        Grid.SetColumn(row, 1);
        grid.Children.Add(row);
        return grid;
    }

    /// <summary>An on/off line with the loading-screen style switch (a lit 3 px bar when on).</summary>
    private Button SwitchRow(string label, string? hint, bool on, Action<bool> set)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel();
        left.Children.Add(new TextBlock { Text = label, Style = Res<Style>("Body") });
        if (hint is not null)
        {
            left.Children.Add(Muted(hint, 0, 2, 0));
        }
        grid.Children.Add(left);
        var track = new Border { Style = Res<Style>("Switch"), Margin = new Thickness(16, 0, 0, 0) };
        if (on)
        {
            track.Background = Res<Brush>("OnBrush");
            track.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 0, Color = Res<Color>("OnColor"), Opacity = 0.55 };
        }
        Grid.SetColumn(track, 1);
        grid.Children.Add(track);
        var b = new Button
        {
            Content = grid,
            Style = Res<Style>("MenuRow"),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(118, 4, 0, 0),
        };
        System.Windows.Automation.AutomationProperties.SetName(b, $"{label}: {(on ? "on" : "off")}");
        b.Click += (_, _) => set(!on);
        return b;
    }

    private TextBlock Muted(string text, double left, double top, double bottom) =>
        new() { Text = text, Style = Res<Style>("Muted"), FontSize = 11, Margin = new Thickness(left, top, 0, bottom) };

    private T Res<T>(string key) => (T)FindResource(key);

    private static string TvModeLabel(TvModeAction a) => a switch
    {
        TvModeAction.TurnOn => "Turn on",
        TvModeAction.TurnOff => "Turn off",
        TvModeAction.Toggle => "Switch on/off",
        _ => "No change",
    };

    private static string HomeLabel(HomeAction a) => a switch
    {
        HomeAction.Open => "Open / to the front",
        HomeAction.CloseToBackground => "Close to the tray",
        _ => "Nothing",
    };

    private static string MouseLabel(MouseLockAction a) => a switch
    {
        MouseLockAction.Lock => "Lock to the desk",
        MouseLockAction.Unlock => "Unlock",
        _ => "No change",
    };

    private static string DetectionName(TvDetection d) => d switch
    {
        TvDetection.AndroidTvAdb => "Android TV detection",
        TvDetection.PingOnly => "ping-only detection",
        _ => "manual mode",
    };
}
