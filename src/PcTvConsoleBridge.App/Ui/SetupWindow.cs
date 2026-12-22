using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PcTvConsoleBridge.App.Ui.Pages;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Tv;
using static PcTvConsoleBridge.Core.Localization;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// First-run setup: Welcome → TV → Sound → Console home → Done, using the same pages as Settings over one draft.
/// Each step can be skipped (its settings stay as they were). Nothing is saved until Finish; "Set up later" (or
/// closing it) leaves the app as it was, and the setup can be started again from the tray menu or Settings → General.
/// </summary>
internal sealed class SetupWindow : Window
{
    private readonly SettingsDraft _draft;
    private readonly Func<AppSettings, bool> _save;
    private readonly Action? _later;
    private readonly UiKit _kit;
    private readonly (string Title, string[] Prefixes, Func<UIElement> Page, Func<AppSettings, AppSettings>? Skip)[] _steps;
    private readonly HashSet<int> _skipped = [];
    private readonly System.Windows.Controls.Primitives.UniformGrid _progress = new() { Rows = 1, Margin = new Thickness(24, 4, 24, 10) };
    private readonly StackPanel _leftButtons = new() { Orientation = Orientation.Horizontal };
    private bool _finished;
    private readonly TextBlock _stepTitle = new();
    private readonly ContentControl _problems = new() { Focusable = false };
    private readonly ContentControl _page = new() { Focusable = false };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly ScrollViewer _scroll;
    private int _index;

    /// <param name="saved">The settings in use while the setup is open: a skipped step keeps these. Asked at that moment,
    /// because the tray menu can change some meanwhile.</param>
    /// <param name="later">Called when it closes without Finish.</param>
    public SetupWindow(SettingsDraft draft, Func<AppSettings> saved, AppPaths paths, Func<AppSettings, bool> save, Action? later = null)
    {
        ArgumentNullException.ThrowIfNull(saved);
        _draft = draft;
        _save = save;
        _later = later;
        _kit = new UiKit(this);
        _steps =
        [
            ("Welcome", [], Welcome, null),
            ("TV", ["TV:", "Behaviour:"], () => new TvPage(draft), s => s with { Tv = saved().Tv, Desk = saved().Desk }),
            ("Sound", ["Sound:"], () => new SoundPage(draft), s => s with { Sound = saved().Sound }),
            ("Console home", ["Launcher:"], () => new ConsoleHomePage(draft), s => s with { Launcher = saved().Launcher }),
            ("Done", [], Done, null),
        ];
        Closed += (_, _) =>
        {
            if (!_finished)
            {
                _later?.Invoke();
            }
        };
        Title = "Set up - PlayBridge";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 900;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var header = new Grid { Margin = new Thickness(24, 18, 24, 6), Background = System.Windows.Media.Brushes.Transparent };
        header.Children.Add(new TextBlock { Style = (Style)FindResource("Heading"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center }.ShowSpaced("Set up"));
        _stepTitle.Style = (Style)FindResource("Muted");
        _stepTitle.HorizontalAlignment = HorizontalAlignment.Right;
        _stepTitle.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(_stepTitle);
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        };
        var body = new StackPanel { Margin = new Thickness(24, 0, 32, 8) };
        body.Children.Add(_problems);
        body.Children.Add(_page);
        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };
        var buttonBar = new DockPanel { Margin = new Thickness(24, 8, 24, 20), LastChildFill = false };
        DockPanel.SetDock(_leftButtons, Dock.Left);
        DockPanel.SetDock(_buttons, Dock.Right);
        buttonBar.Children.Add(_leftButtons);
        buttonBar.Children.Add(_buttons);
        var top = new StackPanel();
        top.Children.Add(header);
        top.Children.Add(_progress);
        var dock = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(buttonBar, Dock.Bottom);
        dock.Children.Add(top);
        dock.Children.Add(buttonBar);
        dock.Children.Add(_scroll);
        Content = new Border { Style = (Style)FindResource("Panel"), Margin = new Thickness(16), Child = dock };
        Loaded += (_, _) => _scroll.MaxHeight = SystemParameters.WorkArea.Height * 0.8 - 140;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
        _draft.Changed += (_, _) => ShowProblems();
        Show(0);
    }

    /// <summary>Sensible first guesses for a new user (only where nothing is set yet).</summary>
    public static AppSettings WithGuesses(AppSettings s)
    {
        ArgumentNullException.ThrowIfNull(s);
        ScreenSnapshot screens = ScreenReader.Read();
        if (s.Tv.ScreenId.Length == 0)
        {
            // The TV is usually the biggest screen that isn't Windows' main display.
            ScreenDetails? tv = screens.Screens.Where(x => !x.Screen.IsPrimary)
                .OrderByDescending(x => (long)x.Screen.Bounds.Width * x.Screen.Bounds.Height).FirstOrDefault();
            if (tv is not null)
            {
                s = s with { Tv = s.Tv with { ScreenId = tv.Screen.HardwareId } };
            }
        }
        if (s.Tv.AdbPath.Length == 0 && AdbTools.FindAdb() is string adb)
        {
            s = s with { Tv = s.Tv with { AdbPath = adb, Detection = s.Tv.Detection == TvDetection.Manual ? TvDetection.AndroidTvAdb : s.Tv.Detection } };
        }
        if (s.Launcher.Kind == LauncherKind.None && ConsoleHomePage.PlayniteInstalled(""))
        {
            s = s with { Launcher = s.Launcher with { Kind = LauncherKind.Playnite } };
        }
        else if (s.Launcher.Kind == LauncherKind.None && Platform.Launchers.SteamBigPictureHome.FindSteamExe("") is not null)
        {
            s = s with { Launcher = s.Launcher with { Kind = LauncherKind.SteamBigPicture } };
        }
        return s;
    }

    private void Show(int index)
    {
        _index = index;
        _stepTitle.Text = Tr("Step {0} of {1} · {2}", index + 1, _steps.Length, Tr(_steps[index].Title));
        _progress.Children.Clear();
        for (int i = 0; i < _steps.Length; i++)
        {
            // Thin bars like the loading screen: done and current steps in the accent color, skipped ones dimmed.
            _progress.Children.Add(new Border
            {
                Height = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0),
                Background = _kit.Brush(i <= index ? "AccentBrush" : "TrackBrush"),
                Opacity = _skipped.Contains(i) ? 0.35 : 1,
                ToolTip = _steps[i].Title + (_skipped.Contains(i) ? " (skipped)" : ""),
            });
        }
        UIElement page = _steps[index].Page();
        (page as SettingsPageBase)?.EnsureBuilt();
        _page.Content = page;
        _scroll.ScrollToTop();
        ShowProblems();
    }

    /// <summary>For --render-ui: a given step, with some steps marked skipped.</summary>
    internal void ShowForPicture(int index, params int[] skipped)
    {
        _skipped.UnionWith(skipped);
        Show(index);
    }

    private void ShowProblems()
    {
        _problems.Content = _kit.Problems(_draft.ProblemsFor(_steps[_index].Prefixes));
        FocusKeeper.Around(_buttons, FillButtons);
    }

    private void FillButtons()
    {
        _buttons.Children.Clear();
        _leftButtons.Children.Clear();
        bool last = _index == _steps.Length - 1;
        _leftButtons.Children.Add(_kit.SmallButton("Set up later", Close));
        if (_index > 0)
        {
            _buttons.Children.Add(_kit.SmallButton("Back", () => Show(_index - 1)));
        }
        if (_steps[_index].Skip is Func<AppSettings, AppSettings> skip)
        {
            _buttons.Children.Add(_kit.SmallButton("Skip this step", () =>
            {
                _draft.Update(skip);
                _skipped.Add(_index);
                Show(_index + 1);
            }));
        }
        _buttons.Children.Add(last
            ? _kit.SmallButton("Finish", Finish, _draft.Problems.Count == 0)
            : _kit.SmallButton(_index == 0 ? "Start" : "Next", () =>
            {
                _skipped.Remove(_index);
                Show(_index + 1);
            }));
        foreach (FrameworkElement b in _buttons.Children.OfType<FrameworkElement>().Skip(1))
        {
            b.Margin = new Thickness(8, 0, 0, 0);
        }
    }

    private void Finish()
    {
        if (_save(_draft.Current))
        {
            _finished = true;
            Close();
        }
    }

    private StackPanel Welcome()
    {
        var p = new StackPanel();
        p.Children.Add(_kit.Card("Welcome", null,
            _kit.Body("PlayBridge turns the TV on your PC's HDMI output into a game console, while your desk stays yours."),
            _kit.Muted("When the TV shows the PC, your games, emulators and console home (Playnite, Steam Big Picture …) go to the TV with their sound. " +
                       "When it switches away, everything comes back to your desk.", 12, new Thickness(0, 8, 0, 0)),
            _kit.Muted("This takes a couple of minutes: which screen is the TV, how the app can tell it shows the PC, where sound " +
                       "should go, and your console home. Everything can be changed later in Settings.", 12, new Thickness(0, 8, 0, 0)),
            _kit.Muted("Skip any step you're not ready for, or press “Set up later”: the tray menu has “Set up…” " +
                       "until it's done.", 12, new Thickness(0, 8, 0, 0))));
        p.Children.Add(_kit.Card("Good to have ready", null,
            _kit.Muted("• The TV connected over HDMI as an extended screen (not mirrored).", 12),
            _kit.Muted("• For automatic detection on an Android/Google TV: network debugging turned on (Settings → System → Developer options), " +
                       "and Google's platform-tools (ADB) unzipped somewhere. The ADB setup guide in Settings → TV shows each step.", 12),
            _kit.Muted("• The TV's name or IP address on your network (a fixed address is best).", 12)));
        return p;
    }

    private StackPanel Done()
    {
        var p = new StackPanel();
        var problems = _draft.Problems;
        p.Children.Add(_kit.Card(problems.Count == 0 ? "Ready" : "Almost ready",
            problems.Count == 0 ? "Press Finish to save. The app starts working straight away." : "Go back and fix the steps marked with problems first.",
            _kit.Switch("Start with Windows", "Recommended: then the TV works as a console from the moment you sign in.",
                _draft.Current.General.StartWithWindows, v =>
                {
                    _draft.Update(s => s with { General = s.General with { StartWithWindows = v } });
                    Show(_index);
                }),
            _kit.Muted("What the Xbox button and TV switches do is set in Settings → Behaviour; the defaults suit most people.", 12, new Thickness(0, 10, 0, 0))));
        if (_skipped.Count > 0)
        {
            string names = string.Join(", ", _skipped.Order().Select(i => _steps[i].Title));
            p.Children.Add(_kit.Card("Skipped", null,
                _kit.Muted($"{names}: left as it was. Set it up later in Settings, or run this setup again from the tray menu or " +
                           "Settings → General.", 12)));
        }
        return p;
    }
}
