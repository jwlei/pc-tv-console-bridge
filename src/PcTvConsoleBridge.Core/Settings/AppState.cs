using PcTvConsoleBridge.Core.Placement;

namespace PcTvConsoleBridge.Core.Settings;

/// <summary>What the app remembers by itself (not settings). Stored as %APPDATA%\PcTvConsoleBridge\state.json.</summary>
public sealed record AppState
{
    public int Version { get; init; } = 1;

    /// <summary>Programs (lower-case exe names) whose sound was sent to the TV.</summary>
    public IReadOnlyList<string> SoundOnTv { get; init; } = [];

    /// <summary>Remembered window spots per program: "exe|tv" / "exe|desk".</summary>
    public IReadOnlyDictionary<string, SavedPlacement> Placements { get; init; } = new Dictionary<string, SavedPlacement>();

    /// <summary>How long the console home took to appear (seconds), most recent last; for the loading screen.</summary>
    public IReadOnlyList<double> HomeStartSeconds { get; init; } = [];

    /// <summary>How long the console home took to come back after a game (seconds), most recent last.</summary>
    public IReadOnlyList<double> HomeReturnSeconds { get; init; } = [];

    /// <summary>Games the app gave the "full resolution" compatibility flag (full paths), so it can undo exactly those.</summary>
    public IReadOnlyList<string> FullResolutionExes { get; init; } = [];

    /// <summary>Games the user said "no" to when asked about full resolution (full paths): not asked again.</summary>
    public IReadOnlyList<string> FullResolutionDeclined { get; init; } = [];

    /// <summary>Programs (exe names) the user said aren't a game's launcher when asked: not asked again.</summary>
    public IReadOnlyList<string> LauncherSuggestionsDeclined { get; init; } = [];

    /// <summary>The user chose "Set up later": the first-run setup doesn't open by itself (tray → Set up… does).</summary>
    public bool SetupPostponed { get; init; }

    /// <summary>The app changed the display layout for TV mode (not saved in Windows): put back at the next start if
    /// the app didn't get to it (crash, power cut).</summary>
    public bool DisplaysChanged { get; init; }

    /// <summary>The app turned HDR on on the TV: turned back off the same way.</summary>
    public bool HdrTurnedOn { get; init; }

    /// <summary>The screen HDR was turned on for (another TV may be chosen meanwhile). Empty = the TV in the settings.</summary>
    public string HdrScreenId { get; init; } = "";
}
