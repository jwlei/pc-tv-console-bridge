namespace PcTvConsoleBridge.Core.Sound;

public enum SoundCheckResult
{
    /// <summary>Not decided yet: keep checking.</summary>
    Waiting,

    /// <summary>Its sound plays on the chosen output.</summary>
    Moved,

    /// <summary>It still plays elsewhere: it keeps an already-open output until it restarts (older games, Firefox).</summary>
    StayedElsewhere,

    /// <summary>It played no sound during the whole check (nothing to say).</summary>
    NoSound,
}

/// <summary>
/// After a program's sound was sent to an output, checks where it really plays: Windows accepting the setting doesn't
/// mean an already-open sound output follows it. Programs that open their output through Windows' default follow
/// at once; many older games and browsers only when they restart (or the tab reloads).
/// </summary>
public static class SoundCheck
{
    /// <summary>How long a program gets to move its sound before the user is told.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(6);

    /// <param name="target">The output it was sent to.</param>
    /// <param name="outputsInUse">The outputs its processes currently have sound sessions on.</param>
    /// <param name="elapsed">Time since it was sent.</param>
    /// <param name="grace">How long it gets (default <see cref="Grace"/>; browsers: <see cref="Browsers.CheckAfter"/>).</param>
    public static (SoundCheckResult Result, string? Elsewhere) Evaluate(string target, IReadOnlyCollection<string> outputsInUse, TimeSpan elapsed,
        TimeSpan? grace = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(outputsInUse);
        if (outputsInUse.Contains(target, StringComparer.OrdinalIgnoreCase))
        {
            return (SoundCheckResult.Moved, null);
        }
        if (elapsed < (grace ?? Grace))
        {
            return (SoundCheckResult.Waiting, null);
        }
        string? other = outputsInUse.FirstOrDefault();
        return other is null ? (SoundCheckResult.NoSound, null) : (SoundCheckResult.StayedElsewhere, other);
    }
}
