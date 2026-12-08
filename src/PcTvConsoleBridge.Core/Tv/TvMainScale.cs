namespace PcTvConsoleBridge.Core.Tv;

/// <summary>When the app had the TV as Windows' main display (wall-clock times, to compare with process start times).</summary>
public sealed record TvMainPeriod(DateTime From, DateTime Until);

/// <summary>
/// Some programs read the main display's scaling once, when they start, and keep it until they restart. Steam is one:
/// started while the TV (300 %) is the main display — Playnite starts it to launch a Steam game — it draws itself 3×
/// at the desk afterwards, and its minimum window size (3× its usual 1010×600) no longer fits a desk screen.
/// </summary>
public static class TvMainScale
{
    /// <summary>A program starting just as the layout came back may still have read the TV's scaling.</summary>
    public static readonly TimeSpan AfterRestore = TimeSpan.FromSeconds(5);

    /// <summary>True when a program that started at <paramref name="startedAt"/> (null = not running) took the TV's
    /// scaling: it started while the TV was the main display.</summary>
    public static bool StartedDuring(DateTime? startedAt, TvMainPeriod? period) =>
        startedAt is DateTime started && period is not null
        && started >= period.From && started <= period.Until + AfterRestore;
}

/// <summary>
/// Steam first: when TV mode is about to make the TV the main display and Steam isn't running, Steam is started in the
/// tray before that, so it reads the desk's scaling. A game launch later finds it running (no restart, no 3× at the
/// desk). <see cref="TvMainScale"/> stays the fallback for a Steam that starts while the TV is main anyway.
/// </summary>
public static class SteamFirst
{
    /// <summary>How long Steam's window process (steamwebhelper.exe) runs before it has read the scaling.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);

    /// <summary>Longest wait for Steam (it may be updating itself): the TV becomes the main display anyway.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public static bool ShouldStart(bool tvBecomesMain, bool steamInstalled, bool steamRunning) =>
        tvBecomesMain && steamInstalled && !steamRunning;

    /// <summary>Done waiting: Steam's window process has run for <see cref="Settle"/> (first seen at
    /// <paramref name="webHelperSeenAt"/>, null = not yet), or <see cref="Timeout"/> passed.</summary>
    public static bool DoneWaiting(TimeSpan elapsed, TimeSpan? webHelperSeenAt) =>
        elapsed >= Timeout || (webHelperSeenAt is TimeSpan seen && elapsed - seen >= Settle);
}
