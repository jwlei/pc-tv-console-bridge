namespace PcTvConsoleBridge.Core.Tv;

/// <summary>What the app knows when it considers taking the TV out of Windows' screen layout (TV mode off).</summary>
/// <param name="LastCheck">The TV check's latest result, null before the first one.</param>
/// <param name="SinceTvModeOff">How long ago TV mode turned off; null when it hasn't been on since the app started.</param>
public sealed record DisconnectContext(
    bool TvMode,
    bool TvInLayout,
    TvObservation? LastCheck,
    TimeSpan? SinceTvModeOff,
    bool HomeOnTv,
    bool HomeBusy,
    bool GameOnTv);

/// <summary>
/// "Disconnect the TV while TV mode is off": the TV stays in Windows' layout while it is off or on another input
/// (TVs keep the HDMI link alive), so windows dragged towards it jump to its scaling and the mouse gets lost on a dark
/// screen. Taking it out of the layout (not saved in Windows) avoids that. This decides when it is safe.
/// </summary>
public static class TvDisconnect
{
    /// <summary>After TV mode turns off, windows go back to the desk first (they would otherwise be moved by Windows,
    /// at the TV's scaling).</summary>
    public static readonly TimeSpan AfterTvModeOff = TimeSpan.FromSeconds(5);

    /// <summary>Why not now (for the log), or null: disconnect the TV now.</summary>
    public static string? WhyNot(DisconnectContext c)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.TvMode)
        {
            return "TV mode is on";
        }
        if (!c.TvInLayout)
        {
            return "the TV isn't in Windows' layout";
        }
        if (c.LastCheck is not TvObservation check)
        {
            return "the TV hasn't been checked yet";
        }
        if (check.Answers && check.Input == PcInput.Shown)
        {
            return "the TV shows the PC";   // e.g. TV mode switched off by hand while watching the desktop
        }
        if (check.Answers && check.Input == PcInput.Unknown)
        {
            return "the TV's input is unknown right now";
        }
        if (c.SinceTvModeOff is TimeSpan since && since < AfterTvModeOff)
        {
            return "windows are going back to the desk";
        }
        if (c.HomeBusy)
        {
            return "the console home is starting or closing";
        }
        if (c.HomeOnTv)
        {
            return "the console home is on the TV";
        }
        if (c.GameOnTv)
        {
            return "a game is on the TV";
        }
        return null;
    }
}
