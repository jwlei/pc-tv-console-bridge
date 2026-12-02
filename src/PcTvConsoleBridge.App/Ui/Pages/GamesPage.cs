using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Games;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → Games: which programs count as games (folders), games' own launchers, ignored programs, and full
/// resolution on the TV.</summary>
internal sealed class GamesPage(SettingsDraft draft) : SettingsPageBase(draft)
{
    private IReadOnlyList<string>? _found;

    protected override void Build()
    {
        GameSettings g = S.Games;
        var found = new System.Windows.Controls.StackPanel();
        found.Children.Add(Kit.Switch("Find game folders automatically", "Steam, Epic, GOG, Ubisoft and Xbox (X:\\XboxGames) libraries.",
            g.AutoDetect, v => Set(x => x with { Games = x.Games with { AutoDetect = v } })));
        if (g.AutoDetect)
        {
            if (_found is null)
            {
                found.Children.Add(Kit.Muted("Looking…"));
                _ = FindAsync();
            }
            else
            {
                found.Children.Add(Kit.Muted(_found.Count == 0 ? "None found." : $"Found {_found.Count}:"));
                foreach (string f in _found)
                {
                    found.Children.Add(Kit.Muted("   " + f, 11, new System.Windows.Thickness(0, 1, 0, 0)));
                }
            }
        }
        Root.Children.Add(Kit.Card("Game folders", "Every program inside a game folder counts as a game (emulators too): its windows go to the TV in TV mode.", found));

        Root.Children.Add(Kit.Card("More game folders", "Folders the automatic search doesn't know, e.g. D:\\Games or your emulators.",
            Kit.ListEditor(g.ExtraFolders, l => Set(x => x with { Games = x.Games with { ExtraFolders = l } }), "Add a folder",
                pickToAdd: () => UiKit.PickFolder("Choose a game folder"),
                check: t => GameCatalog.NormalizeRoot(t) is null ? "A whole drive can't be a game folder." : null)));

        Root.Children.Add(Kit.Card("Game launchers",
            "Games that open their own launcher first (press Play there) and go back to it when you quit. The launcher is kept on " +
            "the TV like a game, and closed when it comes back after the game, so you land in the console home.",
            Kit.ListEditor(g.LauncherExes, l => Set(x => x with { Games = x.Games with { LauncherExes = l } }), "Add a launcher program, e.g. launcher.exe",
                pickToAdd: () => PickProgram("Choose the game's launcher program"), check: CheckProgram)));

        Root.Children.Add(Kit.Card("Programs to ignore", "Programs inside game folders that are never moved or treated as games (crash reporters, tools…).",
            Kit.ListEditor(g.IgnoredExes, l => Set(x => x with { Games = x.Games with { IgnoredExes = l } }), "Add a program, e.g. crashhandler.exe",
                pickToAdd: () => PickProgram("Choose the program to ignore"), check: CheckProgram)));

        Root.Children.Add(Kit.Card("Full resolution on the TV", null,
            Kit.Switch("Let games use the TV's full resolution",
                "Games that would only see a scaled-down TV (e.g. 1280×720 on a 4K TV at 300 % scaling) get Windows' " +
                "\"high DPI scaling: Application\" setting; they use it from their next start. Turning this off removes it again " +
                "from the games the app changed.",
                g.FullResolutionOnTv, v => Set(x => x with { Games = x.Games with { FullResolutionOnTv = v } }))));
    }

    /// <summary>Only the file name is kept: the same game may live in another folder later.</summary>
    private static string? PickProgram(string title) =>
        UiKit.PickExe(title, null) is string path ? System.IO.Path.GetFileName(path) : null;

    private string? CheckProgram(string name) =>
        !SettingsValidator.IsExeFileName(name) ? "Enter a program file name such as game.exe (no folder)."
        : S.Games.LauncherExes.Concat(S.Games.IgnoredExes).Contains(name, StringComparer.OrdinalIgnoreCase) ? "It's already in a list on this page."
        : null;

    private async Task FindAsync()
    {
        _found = await Task.Run(GameFolderFinder.Find);
        Rebuild();
    }
}
