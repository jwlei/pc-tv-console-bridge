using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PcTvConsoleBridge.App.Ui.Pages;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Screens;
using PcTvConsoleBridge.Platform.Tv;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// First-run setup: Welcome → TV → Sound → Console home → Done, using the same pages as Settings over one draft.
/// Nothing is saved until Finish; closing it early leaves the app as it was (it offers the setup again next start).
/// </summary>
internal sealed class SetupWindow : Window
{
    private readonly SettingsDraft _draft;
    private readonly Func<AppSettings, bool> _save;
    private readonly UiKit _kit;
    private readonly (string Title, string[] Prefixes, Func<UIElement> Page)[] _steps;
    private readonly TextBlock _stepTitle = new();
    private readonly ContentControl _problems = new() { Focusable = false };
    private readonly ContentControl _page = new() { Focusable = false };
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly ScrollViewer _scroll;
    private int _index;

    public SetupWindow(SettingsDraft draft, AppPaths paths, Func<AppSettings, bool> save)
    {
        _draft = draft;
        _save = save;
        _kit = new UiKit(this);
        _steps =
        [
            ("Welcome", [], Welcome),
            ("TV", ["TV:"], () => new TvPage(draft)),
            ("Sound", ["Sound:"], () => new SoundPage(draft)),
            ("Console home", ["Launcher:"], () => new ConsoleHomePage(draft)),
            ("Done", [], Done),
        ];
        Title = "Set up - PC-TV Console Bridge";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 900;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var header = new Grid { Margin = new Thickness(24, 18, 24, 6), Background = System.Windows.Media.Brushes.Transparent };
        header.Children.Add(new TextBlock { Text = Text.Spaced("Set up"), Style = (Style)FindResource("Heading"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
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
        _buttons.Margin = new Thickness(24, 8, 24, 20);
        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_buttons, Dock.Bottom);
        dock.Children.Add(header);
        dock.Children.Add(_buttons);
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
        _stepTitle.Text = $"Step {index + 1} of {_steps.Length} · {_steps[index].Title}";
        UIElement page = _steps[index].Page();
        (page as SettingsPageBase)?.EnsureBuilt();
        _page.Content = page;
        _scroll.ScrollToTop();
        ShowProblems();
    }

    private void ShowProblems()
    {
        _problems.Content = _kit.Problems(_draft.ProblemsFor(_steps[_index].Prefixes));
        _buttons.Children.Clear();
        bool last = _index == _steps.Length - 1;
        if (_index == 0)
        {
            _buttons.Children.Add(_kit.SmallButton("Not now", Close));
        }
        else
        {
            _buttons.Children.Add(_kit.SmallButton("Back", () => Show(_index - 1)));
        }
        _buttons.Children.Add(last
            ? _kit.SmallButton("Finish", Finish, _draft.Problems.Count == 0)
            : _kit.SmallButton("Next", () => Show(_index + 1)));
    }

    private void Finish()
    {
        if (_save(_draft.Current))
        {
            Close();
        }
    }

    private StackPanel Welcome()
    {
        var p = new StackPanel();
        p.Children.Add(_kit.Card("Welcome", null,
            _kit.Body("PC-TV Console Bridge turns the TV on your PC's HDMI output into a game console, while your desk stays yours."),
            _kit.Muted("When the TV shows the PC, your games, emulators and console home (Playnite) go to the TV with their sound. " +
                       "When it switches away, everything comes back to your desk.", 12, new Thickness(0, 8, 0, 0)),
            _kit.Muted("This takes a couple of minutes: which screen is the TV, how the app can tell it shows the PC, where sound " +
                       "should go, and your console home. Everything can be changed later in Settings.", 12, new Thickness(0, 8, 0, 0))));
        p.Children.Add(_kit.Card("Good to have ready", null,
            _kit.Muted("• The TV connected over HDMI as an extended screen (not mirrored).", 12),
            _kit.Muted("• For automatic detection on an Android/Google TV: network debugging turned on (Settings → System → Developer options), " +
                       "and Android platform-tools (adb.exe) unzipped somewhere.", 12),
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
            _kit.Muted("What the Xbox button and TV switches do is set in Settings → Actions; the defaults suit most people.", 11, new Thickness(0, 10, 0, 0))));
        return p;
    }
}
