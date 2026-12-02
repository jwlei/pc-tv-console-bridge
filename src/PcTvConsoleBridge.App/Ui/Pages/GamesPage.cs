using PcTvConsoleBridge.Core.Games;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Platform.Games;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → Games: which programs count as games (folders), games' own launchers, ignored programs, and full
/// resolution on the TV.</summary>
internal sealed class GamesPage(SettingsDraft draft, Action? forgetAnswers = null) : SettingsPageBase(draft)
{
    private IReadOnlyList<string>? _found;
    private string? _pendingProgram;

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

        Root.Children.Add(Kit.Card("Per-program options",
            "Choices for single programs, e.g. a game you play at the desk, or one whose launcher opens first.",
            ProgramOptionsEditor()));

        var full = new System.Windows.Controls.StackPanel();
        full.Children.Add(Kit.Choices(
            [
                (FullResolutionMode.Ask, "Ask for each game", true),
                (FullResolutionMode.Automatic, "Automatic", true),
                (FullResolutionMode.Off, "Off", true),
            ],
            g.FullResolution, m => Set(x => x with { Games = x.Games with { FullResolution = m } }), "Full resolution on the TV"));
        full.Children.Add(Kit.Muted(
            "Games that only see a scaled-down TV (e.g. 1280×720 on a 4K TV at 300 % scaling) can get Windows' \"high DPI scaling: " +
            "Application\" setting, so they use the TV's full resolution from their next start. It also applies at the desk, where " +
            "their text may get smaller. Choosing Off removes it again from the games the app changed.", 11, new System.Windows.Thickness(0, 6, 0, 0)));
        if (g.FullResolution == FullResolutionMode.Ask && forgetAnswers is not null)
        {
            System.Windows.Controls.Button? forget = null;
            forget = Kit.SmallButton("Ask again for games I said no to", () =>
            {
                forgetAnswers();
                int at = full.Children.IndexOf(forget);
                full.Children.RemoveAt(at);
                full.Children.Insert(at, Kit.Muted("Done: those games will be asked about again.", 11, new System.Windows.Thickness(0, 8, 0, 0)));
            });
            forget.Margin = new System.Windows.Thickness(0, 8, 0, 0);
            forget.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            full.Children.Add(forget);
        }
        Root.Children.Add(Kit.Card("Full resolution on the TV", null, full));
    }

    private System.Windows.Controls.StackPanel ProgramOptionsEditor()
    {
        var panel = new System.Windows.Controls.StackPanel();
        IReadOnlyList<ProgramOption> options = ProgramOptions.From(S);
        if (_pendingProgram is not null && options.Any(p => string.Equals(p.Exe, _pendingProgram, StringComparison.OrdinalIgnoreCase)))
        {
            _pendingProgram = null;   // it has an option now: it's in the lists
        }
        IEnumerable<ProgramOption> rows = _pendingProgram is null ? options
            : [.. options, new ProgramOption(_pendingProgram, StaysAtDesk: false, IsLauncher: false, SoundStays: false, NoFullResolution: false)];
        foreach (ProgramOption o in rows)
        {
            var row = new System.Windows.Controls.Grid { Margin = new System.Windows.Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(200) });
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) });
            row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = System.Windows.GridLength.Auto });
            row.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = o.Exe, Style = (System.Windows.Style)FindResource("Body"), VerticalAlignment = System.Windows.VerticalAlignment.Center,
                TextTrimming = System.Windows.TextTrimming.CharacterEllipsis, ToolTip = o.Exe,
            });
            var chips = new System.Windows.Controls.WrapPanel();
            chips.Children.Add(Kit.Toggle("Stays at the desk", o.StaysAtDesk, v => Set(x => ProgramOptions.With(x, o with { StaysAtDesk = v })), o.Exe,
                "Never moved to the TV or treated as a game (crash reporters, tools, games you play at the desk)."));
            chips.Children.Add(Kit.Toggle("Game launcher", o.IsLauncher, v => Set(x => ProgramOptions.With(x, o with { IsLauncher = v })), o.Exe,
                "Opens first and comes back when the game quits: kept on the TV, closed after its game so the console home returns."));
            chips.Children.Add(Kit.Toggle("Sound stays", o.SoundStays, v => Set(x => ProgramOptions.With(x, o with { SoundStays = v })), o.Exe,
                "Its sound is never moved to or from the TV."));
            chips.Children.Add(Kit.Toggle("No full resolution", o.NoFullResolution, v => Set(x => ProgramOptions.With(x, o with { NoFullResolution = v })), o.Exe,
                "Never given Windows' full-resolution scaling setting."));
            System.Windows.Controls.Grid.SetColumn(chips, 1);
            row.Children.Add(chips);
            var remove = Kit.SmallButton("✕", () =>
            {
                if (!o.Any)
                {
                    _pendingProgram = null;
                }
                Set(x => ProgramOptions.Remove(x, o.Exe));
            });
            System.Windows.Automation.AutomationProperties.SetName(remove, "Remove " + o.Exe);
            System.Windows.Controls.Grid.SetColumn(remove, 2);
            row.Children.Add(remove);
            panel.Children.Add(row);
        }
        var input = Kit.Field("", _ => { }, "Add a program", double.NaN);
        var error = Kit.Muted("", 11);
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
            _pendingProgram = name;   // shown with every option off until one is picked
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
        addRow.Margin = new System.Windows.Thickness(0, 8, 0, 0);
        panel.Children.Add(addRow);
        panel.Children.Add(Kit.Muted("Add a program (e.g. game.exe), then pick its options. A program with no option left is removed.", 11));
        panel.Children.Add(error);
        return panel;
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
