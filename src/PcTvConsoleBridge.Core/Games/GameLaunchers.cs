using PcTvConsoleBridge.Core.Windows;

namespace PcTvConsoleBridge.Core.Games;

/// <summary>
/// Games with their own launcher window (press Play, the game opens; quit the game, the launcher comes back). In TV
/// mode the launcher is treated as a game (on the TV, so it can be used with the controller), and when it is back in
/// view after its game closed, it is closed too, so you land in the console home instead of the launcher.
/// <para>A launcher process's first main window is its launcher window. Any other game window (another process, or a
/// later window of the same process) is "the game". When the game's window closes, launcher windows still open (or
/// shown again within <see cref="ReturnWindow"/>) are closed — each once.</para>
/// </summary>
public sealed class GameLaunchers
{
    public static readonly TimeSpan ReturnWindow = TimeSpan.FromSeconds(15);

    private readonly HashSet<string> _exes;
    private readonly Dictionary<int, nint> _launcherWindow = [];
    private readonly HashSet<int> _registered = [];
    private readonly HashSet<nint> _closed = [];
    private TimeSpan? _gameClosedAt;

    public GameLaunchers(IEnumerable<string> launcherExes)
    {
        ArgumentNullException.ThrowIfNull(launcherExes);
        _exes = new HashSet<string>(launcherExes.Select(e => e.Trim()), StringComparer.OrdinalIgnoreCase);
    }

    public bool IsLauncher(string exeName) => _exes.Contains(exeName);

    /// <summary>A window was seen (on the TV or anywhere): remembers a launcher process's launcher window.</summary>
    public void Seen(WindowInfo w)
    {
        ArgumentNullException.ThrowIfNull(w);
        if (IsLauncher(w.ExeName) && w.IsMainWindow && !w.IsMinimized && _registered.Add(w.ProcessId))
        {
            _launcherWindow[w.ProcessId] = w.Handle;
        }
    }

    /// <summary>A game window on the TV closed. True when it was a game (not a launcher's own window): its launcher
    /// should go too.</summary>
    public bool GameWindowClosed(nint hwnd, TimeSpan now)
    {
        foreach ((int pid, nint h) in _launcherWindow)
        {
            if (h == hwnd)
            {
                _launcherWindow.Remove(pid);   // the launcher itself closed (the pid stays registered)
                _closed.Remove(hwnd);
                return false;
            }
        }
        _gameClosedAt = now;
        return true;
    }

    /// <summary>Launcher windows to close now: visible, their game closed within <see cref="ReturnWindow"/>. Each is
    /// returned once.</summary>
    public IReadOnlyList<WindowInfo> ToClose(IReadOnlyList<WindowInfo> windows, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(windows);
        if (_gameClosedAt is not TimeSpan at || now - at > ReturnWindow || now < at)
        {
            return [];
        }
        var result = new List<WindowInfo>();
        foreach (WindowInfo w in windows)
        {
            if (w.IsVisible && _launcherWindow.TryGetValue(w.ProcessId, out nint h) && h == w.Handle && _closed.Add(h))
            {
                result.Add(w);
            }
        }
        return result;
    }

    /// <summary>Processes that ended: forget them (pids are reused).</summary>
    public void ForgetExcept(IReadOnlySet<int> runningPids)
    {
        ArgumentNullException.ThrowIfNull(runningPids);
        foreach (int pid in _registered.Where(p => !runningPids.Contains(p)).ToList())
        {
            _registered.Remove(pid);
            if (_launcherWindow.Remove(pid, out nint h))
            {
                _closed.Remove(h);
            }
        }
    }
}
