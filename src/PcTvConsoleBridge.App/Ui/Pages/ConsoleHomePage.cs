using System.Windows.Controls;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → Console home: the launcher shown on the TV (Playnite now; Steam Big Picture and custom
/// launchers in a later version) and its options.</summary>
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
                (LauncherKind.SteamBigPicture, "Steam Big Picture (coming)", false),
                (LauncherKind.Custom, "Other launcher (coming)", false),
            ],
            l.Kind, k => Set(x => x with { Launcher = x.Launcher with { Kind = k } }), "Console home"));
        kind.Children.Add(Kit.Muted(l.Kind == LauncherKind.None
            ? "Without a console home, TV mode only moves games and their sound."
            : "Opened on the TV (Settings → Actions decides when), kept on the TV, and closed to the tray when the TV leaves."));
        Root.Children.Add(Kit.Card("Console home", "The full-screen launcher you use on the TV.", kind));

        if (l.Kind != LauncherKind.Playnite)
        {
            return;
        }
        PlayniteSettings p = l.Playnite;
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
}
