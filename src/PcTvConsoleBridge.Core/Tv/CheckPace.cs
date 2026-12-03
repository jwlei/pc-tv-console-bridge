namespace PcTvConsoleBridge.Core.Tv;

/// <summary>
/// How often the TV is checked: every few seconds at rest, about once a second for a short while when something is
/// likely to change (the Xbox button was pressed, the TV just stopped answering or switched input, the app woke the
/// TV). Thread-safe: the check loop reads it, the UI thread hurries it.
/// </summary>
public sealed class CheckPace
{
    public static readonly TimeSpan Normal = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan Fast = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan FastFor = TimeSpan.FromSeconds(15);

    private readonly Lock _lock = new();
    private TimeSpan? _fastUntil;

    /// <summary>Check often until <paramref name="now"/> + <paramref name="duration"/> (default <see cref="FastFor"/>);
    /// never shortens a longer fast period already running.</summary>
    public void Hurry(TimeSpan now, TimeSpan? duration = null)
    {
        TimeSpan until = now + (duration ?? FastFor);
        lock (_lock)
        {
            if (_fastUntil is not TimeSpan current || until > current)
            {
                _fastUntil = until;
            }
        }
    }

    public bool IsFast(TimeSpan now)
    {
        lock (_lock)
        {
            return _fastUntil is TimeSpan until && now < until;
        }
    }

    /// <summary>The wait before the next check.</summary>
    public TimeSpan Next(TimeSpan now) => IsFast(now) ? Fast : Normal;
}
