namespace PcTvConsoleBridge.Core.Tv;

/// <summary>
/// When to try something again that Windows refused (the display layout while the PC is locked, say): soon at first,
/// then less and less often, for as long as it is still wanted. Without this one refusal was final until the next
/// TV mode.
/// </summary>
public sealed class RetryPace
{
    private readonly TimeSpan[] _gaps;
    private int _failures;
    private TimeSpan _lastFailure;

    /// <param name="gaps">How long to wait after the first failure, the second, …; the last one repeats.</param>
    public RetryPace(params TimeSpan[] gaps)
    {
        ArgumentNullException.ThrowIfNull(gaps);
        ArgumentOutOfRangeException.ThrowIfZero(gaps.Length);
        _gaps = gaps;
    }

    /// <param name="now">A monotonic clock.</param>
    public bool Due(TimeSpan now) => _failures == 0 || now - _lastFailure >= _gaps[Math.Min(_failures, _gaps.Length) - 1];

    public void Failed(TimeSpan now)
    {
        _failures++;
        _lastFailure = now;
    }

    /// <summary>It worked, or things changed enough (the PC was unlocked) to try at once.</summary>
    public void Reset() => _failures = 0;
}
