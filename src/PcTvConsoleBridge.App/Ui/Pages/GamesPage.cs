using System.Windows;
using System.Windows.Controls;
using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Games;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → Games: which programs count as games (folders) and exceptions for single programs.</summary>
internal sealed class GamesPage(SettingsDraft draft) : SettingsPageBase(draft)
{
    private IReadOnlyList<string>? _found;
    private string? _pendingProgram;

    /// <summary>What a program is: one choice, because these exclude each other.</summary>
    private enum ProgramType
    {
        /// <summary>Nothing chosen: a game when it is in a game folder.</summary>
        ByFolder,
        Game,
        Launcher,
        Desk,
    }

    protected override void Build()
    {
        GameSettings g = S.Games;

        var folders = new StackPanel();
        folders.Children.Add(Kit.Group("Libraries", first: true));
        folders.Children.Add(Kit.Switch("Find game libraries automatically", "Steam, Epic, GOG, Ubisoft Connect and the Xbox app (X:\\XboxGames).",
            g.AutoDetect, v => Set(x => x with { Games = x.Games with { AutoDetect = v } })));
        if (g.AutoDetect)
        {
            if (_found is null)
            {
                folders.Children.Add(Kit.Muted("Looking…"));
                _ = FindAsync();
            }
            else
            {
                folders.Children.Add(Kit.Muted(_found.Count == 0 ? "None found." : $"Found {_found.Count}:"));
                foreach (string f in _found)
                {
                    folders.Children.Add(Kit.Muted("   " + f, 12, new Thickness(0, 1, 0, 0)));
                }
            }
        }
        folders.Children.Add(Kit.Group("Your own folders"));
        folders.Children.Add(Kit.Row("More folders",
            Kit.ListEditor(g.ExtraFolders, l => Set(x => x with { Games = x.Games with { ExtraFolders = l } }), "Folders the search doesn't know, e.g. D:\\Games or your emulators.",
                pickToAdd: () => UiKit.PickFolder("Choose a game folder"),
                check: t => GameCatalog.NormalizeRoot(t) is null ? "A whole drive can't be a game folder." : null)));
        Root.Children.Add(Kit.Card("Game folders",
            "Every program inside these folders is a game, emulators too. In TV mode, games and their sound go to the TV.", folders));

        Root.Children.Add(Kit.Card("Per-program options", "Exceptions for single programs.", ProgramOptionsEditor()));
    }

    private StackPanel ProgramOptionsEditor()
    {
        var panel = new StackPanel();
        IReadOnlyList<ProgramOption> options = ProgramOptions.From(S);
        if (_pendingProgram is not null && options.Any(p => string.Equals(p.Exe, _pendingProgram, StringComparison.OrdinalIgnoreCase)))
        {
            _pendingProgram = null;   // it has an option now: it's in the lists
        }
        List<ProgramOption> rows = _pendingProgram is null ? [.. options]
            : [.. options, new ProgramOption(_pendingProgram, StaysAtDesk: false, IsLauncher: false, SoundStays: false, NoFullResolution: false, TvMain: false)];
        if (rows.Count > 0)
        {
            panel.Children.Add(HeaderRow());
        }
        foreach (ProgramOption o in rows)
        {
            panel.Children.Add(ProgramRow(o));
        }

        var input = Kit.Field("", _ => { }, "Add a program", double.NaN);
        var error = Kit.Muted("", 12);
        void Add(string? name)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name))
            {
                return;
            }
            if (!SettingsValidator.IsExeFileName(name))
            {
                error.Text = "Enter a program file name such as game.exe (no folder).";
                return;
            }
            if (ProgramOptions.From(S).Any(p => string.Equals(p.Exe, name, StringComparison.OrdinalIgnoreCase)) ||
                string.Equals(_pendingProgram, name, StringComparison.OrdinalIgnoreCase))
            {
                error.Text = "It's already in the list.";
                return;
            }
            _pendingProgram = name;   // shown without a type until something is chosen
            Rebuild();
        }
        input.KeyDown += (_, k) =>
        {
            if (k.Key == System.Windows.Input.Key.Enter)
            {
                Add(input.Text);
            }
        };
        var addRow = UiKit.FieldWithButtons(input, Kit.SmallButton("Add", () => Add(input.Text)),
            Kit.SmallButton("Browse…", () => Add(PickProgram("Choose the program"))));
        addRow.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(addRow);
        panel.Children.Add(Kit.Muted("Add a program by its file name (e.g. game.exe), then choose its type and options. A program " +
                                     "left at \"By folder\" without options isn't kept in the list.", 11));
        panel.Children.Add(error);

        var legend = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        legend.Children.Add(Kit.Muted("By folder: a game when it is in one of the folders above, otherwise a normal program.", 12, new Thickness(0, 2, 0, 0)));
        legend.Children.Add(Kit.Muted("Game: a game wherever it is. It goes to the TV in TV mode.", 11, new Thickness(0, 2, 0, 0)));
        legend.Children.Add(Kit.Muted("Game launcher: a game's own launcher that opens first and comes back when the game quits. It stays " +
                                      "on the TV and is closed after the game, so the console home comes back.", 11, new Thickness(0, 2, 0, 0)));
        legend.Children.Add(Kit.Muted("Desk program: never moved to the TV and never counted as a game (tools, crash reporters, games " +
                                      "you play at the desk).", 11, new Thickness(0, 2, 0, 0)));
        legend.Children.Add(Kit.Muted("TV main screen: for games that always open on Windows' main display. In TV mode, the TV becomes " +
                                      "the main display as soon as the game starts, and your layout comes back when it ends. Not needed " +
                                      "when the TV is the main display for all of TV mode (Settings → Behaviour).", 11, new Thickness(0, 2, 0, 0)));
        panel.Children.Add(legend);
        return panel;
    }

    private Grid HeaderRow()
    {
        Grid row = Columns();
        string[] heads = ["Program", "Type", "Sound stays put", "Keep its resolution", "TV main screen", ""];
        for (int i = 0; i < 5; i++)
        {
            TextBlock t = Kit.Muted(heads[i], 12, new Thickness(0));
            Grid.SetColumn(t, i);
            row.Children.Add(t);
        }
        row.Margin = new Thickness(0, 0, 0, 2);
        return row;
    }

    private static Grid Columns()
    {
        var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        foreach (GridLength w in new[]
                 {
                     new GridLength(1, GridUnitType.Star), new GridLength(170), new GridLength(120), new GridLength(135),
                     new GridLength(115), new GridLength(48),
                 })
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        }
        return row;
    }

    private Grid ProgramRow(ProgramOption o)
    {
        Grid row = Columns();
        var name = new TextBlock
        {
            Text = o.Exe, Style = (Style)FindResource("Body"), VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = o.Exe, Margin = new Thickness(0, 0, 10, 0),
        };
        row.Children.Add(name);

        ProgramType type = o.StaysAtDesk ? ProgramType.Desk : o.IsLauncher ? ProgramType.Launcher : o.IsGame ? ProgramType.Game : ProgramType.ByFolder;
        ComboBox kind = Kit.Dropdown(
            [(ProgramType.ByFolder, "By folder", true), (ProgramType.Game, "Game", true), (ProgramType.Launcher, "Game launcher", true), (ProgramType.Desk, "Desk program", true)],
            type, t => Set(x => ProgramOptions.With(x, o with
            {
                StaysAtDesk = t == ProgramType.Desk, IsLauncher = t == ProgramType.Launcher, IsGame = t == ProgramType.Game,
            })),
            "Type of " + o.Exe, 156);
        Grid.SetColumn(kind, 1);
        row.Children.Add(kind);

        Button sound = Kit.Check(o.SoundStays, v => Set(x => ProgramOptions.With(x, o with { SoundStays = v })),
            $"{o.Exe}: sound stays put", "Its sound is never moved to or from the TV.");
        Grid.SetColumn(sound, 2);
        row.Children.Add(sound);

        if (type != ProgramType.Desk)
        {
            Button keep = Kit.Check(o.NoFullResolution, v => Set(x => ProgramOptions.With(x, o with { NoFullResolution = v })),
                $"{o.Exe}: keep its resolution", "Never given the full-resolution fix (Settings → Behaviour).");
            Grid.SetColumn(keep, 3);
            row.Children.Add(keep);

            Button main = Kit.Check(o.TvMain, v => Set(x => ProgramOptions.With(x, o with { TvMain = v })),
                $"{o.Exe}: TV main screen", "The TV is Windows' main display while it runs (in TV mode).");
            Grid.SetColumn(main, 4);
            row.Children.Add(main);
        }

        var remove = Kit.SmallButton("✕", () =>
        {
            if (!o.Any)
            {
                _pendingProgram = null;
            }
            Set(x => ProgramOptions.Remove(x, o.Exe));
        });
        remove.ToolTip = "Remove";
        System.Windows.Automation.AutomationProperties.SetName(remove, "Remove " + o.Exe);
        Grid.SetColumn(remove, 5);
        row.Children.Add(remove);
        return row;
    }

    /// <summary>Only the file name is kept: the same game may live in another folder later.</summary>
    private static string? PickProgram(string title) =>
        UiKit.PickExe(title, null) is string path ? System.IO.Path.GetFileName(path) : null;

    private async Task FindAsync()
    {
        _found = await Task.Run(GameFolderFinder.Find);
        Rebuild();
    }
}
