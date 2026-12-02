using System.Windows.Controls;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Launchers;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → Console home: the launcher shown on the TV (Playnite, Steam Big Picture or any other
/// full-screen launcher) and its options.</summary>
internal sealed class ConsoleHomePage(SettingsDraft draft) : SettingsPageBase(draft)
{
    public static string DefaultPlayniteFolder =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Playnite");

    public static bool PlayniteInstalled(string folder) =>
        System.IO.File.Exists(System.IO.Path.Combine(folder.Length > 0 ? folder : DefaultPlayniteFolder, "Playnite.FullscreenApp.exe"));

    protected override void Build()
    {
        LauncherSettings l = S.Launcher;
        var kind = new StackPanel();
        kind.Children.Add(Kit.Choices(
            [
                (LauncherKind.None, "None", true),
                (LauncherKind.Playnite, "Playnite", true),
                (LauncherKind.SteamBigPicture, "Steam Big Picture", true),
                (LauncherKind.Custom, "Other launcher", true),
            ],
            l.Kind, k => Set(x => x with { Launcher = x.Launcher with { Kind = k } }), "Console home"));
        kind.Children.Add(Kit.Muted(l.Kind == LauncherKind.None
            ? "Without a console home, TV mode only moves games and their sound."
            : "Opened on the TV (Settings → Actions decides when), kept on the TV, and sent to the background when the TV leaves."));
        Root.Children.Add(Kit.Card("Console home", "The full-screen launcher you use on the TV.", kind));

        switch (l.Kind)
        {
            case LauncherKind.Playnite:
                BuildPlaynite(l.Playnite);
                break;
            case LauncherKind.SteamBigPicture:
                BuildSteam(l.Steam);
                break;
            case LauncherKind.Custom:
                BuildCustom(l.Custom);
                break;
            default:
                return;
        }
        BuildLoadingScreens(l);
    }

    private void BuildPlaynite(PlayniteSettings p)
    {
        var options = new StackPanel();
        var folder = Kit.Field(p.InstallFolder, v => Type(x => x with { Launcher = x.Launcher with { Playnite = x.Launcher.Playnite with { InstallFolder = v } } }), "Playnite folder");
        options.Children.Add(Kit.Row("Playnite folder", UiKit.FieldWithButtons(folder, Kit.SmallButton("Browse…", () =>
            {
                if (UiKit.PickFolder("Choose Playnite's folder") is string f)
                {
                    Set(x => x with { Launcher = x.Launcher with { Playnite = x.Launcher.Playnite with { InstallFolder = f } } });
                }
            })),
            PlayniteInstalled(p.InstallFolder)
                ? (p.InstallFolder.Length == 0 ? $"Empty = the usual place ({DefaultPlayniteFolder}). Found ✓" : "Found ✓")
                : "Playnite.FullscreenApp.exe isn't in this folder."));
        options.Children.Add(Kit.Row("Start filter preset",
            Kit.Field(p.StartFilterPresetId, v => Type(x => x with { Launcher = x.Launcher with { Playnite = x.Launcher.Playnite with { StartFilterPresetId = v } } }), "Start filter preset ID"),
            "Optional: the ID of a Playnite filter preset Fullscreen mode always opens on. Empty = Playnite's own choice."));
        if (p.StartFilterPresetId.Length > 0)
        {
            options.Children.Add(Kit.Switch("Also reset the filter to installed games, by name",
                "Playnite remembers the last filter separately from the preset.", p.StartFilterInstalledOnly,
                v => Set(x => x with { Launcher = x.Launcher with { Playnite = x.Launcher.Playnite with { StartFilterInstalledOnly = v } } })));
        }
        options.Children.Add(Kit.Muted("In Playnite, keep \"Guide button switches to Fullscreen\" off: this app already handles the Xbox " +
                                       "button and never opens Playnite over a running game.", 11, new System.Windows.Thickness(0, 10, 0, 0)));
        Root.Children.Add(Kit.Card("Playnite", null, options));
    }

    private void BuildSteam(SteamSettings st)
    {
        var options = new StackPanel();
        string? found = SteamBigPictureHome.FindSteamExe(st.ExePath);
        var exe = Kit.Field(st.ExePath, v => Type(x => x with { Launcher = x.Launcher with { Steam = x.Launcher.Steam with { ExePath = v } } }), "steam.exe");
        options.Children.Add(Kit.Row("steam.exe", UiKit.FieldWithButtons(exe, Kit.SmallButton("Browse…", () =>
            {
                if (UiKit.PickExe("Choose steam.exe", st.ExePath) is string f)
                {
                    Set(x => x with { Launcher = x.Launcher with { Steam = x.Launcher.Steam with { ExePath = f } } });
                }
            })),
            found is null
                ? "Steam wasn't found. Install it, or choose steam.exe."
                : st.ExePath.Length == 0 ? $"Empty = found automatically ({found}) ✓" : "Found ✓"));
        options.Children.Add(Kit.Muted("Big Picture is opened and closed through Steam itself; Steam stays in the tray. It is moved to " +
                                       "the TV when it opens on another screen.", 11, new System.Windows.Thickness(0, 10, 0, 0)));
        options.Children.Add(Kit.Muted("In Steam → Settings → Controller, \"Guide button focuses Steam\" lets Steam take the Xbox button too. " +
                                       "Turn it off if you want only this app's Xbox-button actions.", 11, new System.Windows.Thickness(0, 6, 0, 0)));
        Root.Children.Add(Kit.Card("Steam Big Picture", null, options));
    }

    private void BuildCustom(CustomLauncherSettings c)
    {
        var options = new StackPanel();
        options.Children.Add(Kit.Row("Name",
            Kit.Field(c.Name, v => Type(x => x with { Launcher = x.Launcher with { Custom = x.Launcher.Custom with { Name = v } } }), "Launcher name", 260),
            "Shown in menus and notifications. Empty = the program's name."));
        var exe = Kit.Field(c.ExePath, v => Type(x => x with { Launcher = x.Launcher with { Custom = x.Launcher.Custom with { ExePath = v } } }), "Launcher program");
        options.Children.Add(Kit.Row("Program", UiKit.FieldWithButtons(exe, Kit.SmallButton("Browse…", () =>
            {
                if (UiKit.PickExe("Choose the launcher's program", c.ExePath) is string f)
                {
                    Set(x => x with { Launcher = x.Launcher with { Custom = x.Launcher.Custom with { ExePath = f } } });
                }
            })),
            c.ExePath.Length == 0 ? "For example BigBox.exe (LaunchBox Big Box), ES-DE.exe or pegasus-fe.exe."
                : System.IO.File.Exists(c.ExePath) ? "Found ✓" : "This program doesn't exist."));
        options.Children.Add(Kit.Row("Arguments",
            Kit.Field(ArgumentLine.Join(c.Arguments), v => Type(x => x with { Launcher = x.Launcher with { Custom = x.Launcher.Custom with { Arguments = ArgumentLine.Split(v) } } }), "Arguments"),
            "Optional, for example a full-screen switch. Quote arguments that contain spaces. Never run through a command shell."));
        options.Children.Add(Kit.Row("Main window title",
            Kit.Field(c.MainWindowTitle, v => Type(x => x with { Launcher = x.Launcher with { Custom = x.Launcher.Custom with { MainWindowTitle = v } } }), "Main window title", 260),
            "Optional: part of its full-screen window's title. Empty = any big window of the program."));
        options.Children.Add(Kit.Switch("Close it when the TV leaves the PC", "Off = it keeps running in the background.", c.CloseWhenTvLeaves,
            v => Set(x => x with { Launcher = x.Launcher with { Custom = x.Launcher.Custom with { CloseWhenTvLeaves = v } } })));
        options.Children.Add(Kit.Muted("It is moved to the TV when it opens on another screen, and its dialogs follow it.", 11,
            new System.Windows.Thickness(0, 10, 0, 0)));
        Root.Children.Add(Kit.Card(CustomHomeRules.DisplayName(c) is var n && n != "your launcher" ? n : "Other launcher", null, options));
    }

    /// <summary>The TV loading screens: on/off, their words, and a small preview that follows the typing.</summary>
    private void BuildLoadingScreens(LauncherSettings l)
    {
        string home = ConsoleHomeNames.Of(l) ?? "your console home";
        var options = new StackPanel();
        options.Children.Add(Kit.Muted("A calm screen on the TV instead of the bare desktop. Empty fields use the text shown below " +
                                       "them; {home} becomes the console home's name.", 11, new System.Windows.Thickness(0, 0, 0, 6)));
        AddScreen(options, starting: true, $"While {home} starts", l.LoadingScreenOnStart, l.StartTitle, l.StartText,
            on => x => x with { Launcher = x.Launcher with { LoadingScreenOnStart = on } },
            v => x => x with { Launcher = x.Launcher with { StartTitle = v } },
            v => x => x with { Launcher = x.Launcher with { StartText = v } });
        AddScreen(options, starting: false, $"When you quit a game and go back to {home}", l.LoadingScreenOnReturn, l.ReturnTitle, l.ReturnText,
            on => x => x with { Launcher = x.Launcher with { LoadingScreenOnReturn = on } },
            v => x => x with { Launcher = x.Launcher with { ReturnTitle = v } },
            v => x => x with { Launcher = x.Launcher with { ReturnText = v } });
        Root.Children.Add(Kit.Card("Loading screens on the TV", null, options));
    }

    private void AddScreen(StackPanel to, bool starting, string label, bool on, string title, string text,
        Func<bool, Func<AppSettings, AppSettings>> setOn, Func<string, Func<AppSettings, AppSettings>> setTitle,
        Func<string, Func<AppSettings, AppSettings>> setText)
    {
        Button sw = Kit.Switch(label, null, on, v => Set(setOn(v)));
        to.Children.Add(sw);
        if (!on)
        {
            return;
        }
        var previewTitle = new TextBlock
        {
            FontFamily = (System.Windows.Media.FontFamily)FindResource("HeadingFont"), FontWeight = System.Windows.FontWeights.SemiBold,
            FontSize = 20, Foreground = Kit.Brush("SweepBaseBrush"), HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        };
        var previewText = new TextBlock
        {
            Style = (System.Windows.Style)FindResource("Muted"), FontSize = 11, HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        };
        void Refresh()
        {
            (string t, string x) = LoadingScreenText.For(S.Launcher, starting, ConsoleHomeNames.Of(S.Launcher) ?? "your console home");
            previewTitle.Text = Text.Spaced(t);
            previewText.Text = x;
        }
        Refresh();
        to.Children.Add(Kit.Row("Title",
            Kit.Field(title, v => { Type(setTitle(v)); Refresh(); }, "Loading screen title", 260),
            $"Empty = \u201c{LoadingScreenText.DefaultTitle}\u201d"));
        to.Children.Add(Kit.Row("Text below",
            Kit.Field(text, v => { Type(setText(v)); Refresh(); }, "Loading screen text", 260),
            $"Empty = \u201c{(starting ? LoadingScreenText.DefaultStartText : LoadingScreenText.DefaultReturnText)}\u201d"));
        var stack = new StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };
        stack.Children.Add(previewTitle);
        stack.Children.Add(new Border
        {
            Width = 120, Height = 2, CornerRadius = new System.Windows.CornerRadius(1), Background = Kit.Brush("AccentBrush"),
            Margin = new System.Windows.Thickness(0, 10, 0, 6),
        });
        stack.Children.Add(previewText);
        to.Children.Add(new Border
        {
            Child = stack, Height = 120, Width = 360, HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Margin = new System.Windows.Thickness(150, 8, 0, 4), CornerRadius = new System.Windows.CornerRadius(6),
            Background = Kit.Brush("BackgroundBrush"), BorderBrush = Kit.Brush("TrackBrush"), BorderThickness = new System.Windows.Thickness(1),
        });
    }
}
