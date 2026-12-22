namespace PcTvConsoleBridge.Core.Sound;

/// <summary>
/// Notices that a program was closed and started again, from its process IDs at each check. Forget everything
/// (<see cref="Clear"/>) after a time without checks: what ran before then says nothing about a restart now.
/// </summary>
public sealed class RestartWatch
{
    private readonly Dictionary<string, HashSet<int>> _known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// True when only new processes run: the program (re)started since the last look. A new process next to the old ones
    /// is a browser opening a tab, or a second copy that only hands over to the first (Playnite), not a start. The
    /// first look at a program is never a restart.
    /// </summary>
    public bool Restarted(string exe, IReadOnlyCollection<int> pids)
    {
        ArgumentNullException.ThrowIfNull(pids);
        bool restarted = _known.TryGetValue(exe, out HashSet<int>? known) && pids.Count > 0 && !pids.Any(known.Contains);
        _known[exe] = [.. pids];
        return restarted;
    }

    public void Forget(string exe) => _known.Remove(exe);

    public void Clear() => _known.Clear();
}
