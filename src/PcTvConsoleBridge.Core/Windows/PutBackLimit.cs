namespace PcTvConsoleBridge.Core.Windows;

public enum PutBack
{
    /// <summary>Move it to the TV.</summary>
    Move,

    /// <summary>It came off the TV too often: leave it from now on, and say so (returned once per window).</summary>
    GiveUpNow,

    /// <summary>Already given up on.</summary>
    LeaveAlone,
}

/// <summary>
/// A game that puts its own window on a screen of its choice (exclusive fullscreen on the main display, an emulator
/// with a fixed monitor) moves it straight back after the app moved it to the TV. Moving it again every few seconds
/// makes both screens flicker and can leave the game black. After <see cref="MaxMoves"/> moves of the same window
/// within <see cref="Window"/> the app leaves that window where the game wants it.
/// </summary>
public sealed class PutBackLimit
{
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);
    public const int MaxMoves = 3;

    private readonly Dictionary<nint, List<TimeSpan>> _moves = [];
    private readonly HashSet<nint> _leftAlone = [];

    public bool IsLeftAlone(nint hwnd) => _leftAlone.Contains(hwnd);

    /// <summary>The app is about to move this window to the TV.</summary>
    /// <param name="now">A monotonic clock.</param>
    public PutBack Next(nint hwnd, TimeSpan now)
    {
        if (_leftAlone.Contains(hwnd))
        {
            return PutBack.LeaveAlone;
        }
        if (!_moves.TryGetValue(hwnd, out List<TimeSpan>? moves))
        {
            _moves[hwnd] = moves = [];
        }
        moves.RemoveAll(t => now - t > Window);
        if (moves.Count >= MaxMoves)
        {
            _moves.Remove(hwnd);
            _leftAlone.Add(hwnd);
            return PutBack.GiveUpNow;
        }
        moves.Add(now);
        return PutBack.Move;
    }

    /// <summary>The window closed (handles are reused).</summary>
    public void Forget(nint hwnd)
    {
        _moves.Remove(hwnd);
        _leftAlone.Remove(hwnd);
    }

    /// <summary>TV mode turned on again: every window gets a new chance.</summary>
    public void Reset()
    {
        _moves.Clear();
        _leftAlone.Clear();
    }
}
