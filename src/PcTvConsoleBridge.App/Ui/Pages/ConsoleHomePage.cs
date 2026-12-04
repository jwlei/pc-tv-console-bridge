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
            ? "Without one, TV mode only moves games and their sound."
            : "Opened on the TV (when: Settings → Behaviour), kept there, and sent to the background when the TV leaves the PC."));
        Root.Children.Add(Kit.Card("Console home", "The full-screen launcher PlayBridge opens on the TV, like a console's home screen.", kind));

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
            "Optional. The ID of a Playnite filter preset to always open on. Empty = Playnite decides."));
        if (p.StartFilterPresetId.Length > 0)
        {
            options.Children.Add(Kit.Switch("Also reset the filter to installed games, by name",
                "Playnite keeps the last filter apart from the preset.", p.StartFilterInstalledOnly,
                v => Set(x => x with { Launcher = x.Launcher with { Playnite = x.Launcher.Playnite with { StartFilterInstalledOnly = v } } })));
        }
        options.Children.Add(Kit.Muted("Tip: in Playnite, turn off \"Guide button switches to Fullscreen\". PlayBridge already handles the Xbox " +
                                       "button, and never over a running game.", 11, new System.Windows.Thickness(0, 10, 0, 0)));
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
        options.Children.Add(Kit.Muted("Big Picture is opened and closed through Steam, which stays in the tray. It is moved to the TV " +
                                       "if it opens on another screen.", 11, new System.Windows.Thickness(0, 10, 0, 0)));
        options.Children.Add(Kit.Muted("Tip: in Steam → Settings → Controller, turn off \"Guide button focuses Steam\" so only PlayBridge " +
                                       "reacts to the Xbox button.", 11, new System.Windows.Thickness(0, 6, 0, 0)));
        Root.Children.Add(Kit.Card("Steam Big Picture", null, options));
    }

    private void BuildCustom(CustomLauncherSettings c)
    {
        var options = new StackPanel();
        options.Children.Add(Kit.Group("Program", first: true));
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
            "Optional, e.g. a full-screen switch. Put arguments with spaces in quotes."));
        options.Children.Add(Kit.Group("Window"));
        options.Children.Add(Kit.Row("Main window title",
            Kit.Field(c.MainWindowTitle, v => Type(x => x with { Launcher = x.Launcher with { Custom = x.Launcher.Custom with { MainWindowTitle = v } } }), "Main window title", 260),
            "Optional. Part of its full-screen window's title. Empty = its biggest window."));
        options.Children.Add(Kit.Switch("Close it when the TV leaves the PC", "Off = it keeps running in the background.", c.CloseWhenTvLeaves,
            v => Set(x => x with { Launcher = x.Launcher with { Custom = x.Launcher.Custom with { CloseWhenTvLeaves = v } } })));
        options.Children.Add(Kit.Muted("It is moved to the TV when it opens on another screen, and its dialogs follow it.", 11,
            new System.Windows.Thickness(0, 10, 0, 0)));
        Root.Children.Add(Kit.Card(CustomHomeRules.DisplayName(c) is var n && n != "your launcher" ? n : "Other launcher", null, options));
    }
}
