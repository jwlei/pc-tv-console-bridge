namespace PcTvConsoleBridge.Core.Tv;

/// <summary>What the TV says about its input.</summary>
public enum PcInput
{
    /// <summary>The TV is showing the PC.</summary>
    Shown,

    /// <summary>The TV is on something else (or off).</summary>
    NotShown,

    /// <summary>Couldn't ask (ADB not reachable right now): change nothing.</summary>
    Unknown,
}

/// <summary>One check of the TV: does it answer on the network, and what does it show?
/// <see cref="Input"/> only matters when <see cref="Answers"/> is true.</summary>
public readonly record struct TvObservation(bool Answers, PcInput Input)
{
    public static TvObservation NoAnswer => new(false, PcInput.NotShown);
}

public enum TvModeOffReason
{
    /// <summary>The TV still answers but switched to another input.</summary>
    TvLeftPcInput,

    /// <summary>The TV stopped answering (turned off).</summary>
    TvTurnedOff,
}

/// <summary>What to do after one check. Several can be true at once.</summary>
public sealed record TvPresenceDecision(bool TurnTvModeOn, bool SwitchedToPc, TvModeOffReason? TurnTvModeOff)
{
    public static readonly TvPresenceDecision Nothing = new(false, false, null);

    public bool IsNothing => this == Nothing;
}

public sealed record TvPresenceOptions
{
    /// <summary>How long the TV must be away from the PC (or off) before TV mode turns off.</summary>
    public TimeSpan OffDelay { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Lost pings in a row before the TV counts as off (one lost ping is often just Wi-Fi).</summary>
    public int MissesBeforeOff { get; init; } = 2;
}

/// <summary>
/// Decides when TV mode turns on and off from regular TV checks (every ~3 s).
/// <list type="bullet">
/// <item>TV switches to the PC → TV mode on (unless the user switched it off during this visit) and
///   <see cref="TvPresenceDecision.SwitchedToPc"/> (the caller may open the console home).</item>
/// <item>TV leaves the PC or turns off → TV mode off after <see cref="TvPresenceOptions.OffDelay"/>.</item>
/// <item>TV mode switched on by hand while the TV shows something else stays on while the TV answers.</item>
/// <item>TV mode switched off by hand while the PC is shown stays off until the TV leaves the PC and comes back.</item>
/// </list>
/// </summary>
public sealed class TvPresenceMachine
{
    private TvPresenceOptions _options;
    private bool _wasShown;          // the PC was on screen during this visit (TV mode was or is on because of it)
    private bool _prevShown;         // the PC was on screen at the previous check
    private TimeSpan? _goneSince;    // when the PC left the screen
    private int _misses;

    public TvPresenceMachine(TvPresenceOptions? options = null) => _options = Checked(options ?? new TvPresenceOptions());

    /// <summary>
    /// New options (the user changed a setting). What the machine knows about this visit is kept: a fresh machine
    /// wouldn't know that TV mode is on because the TV showed the PC, would take it for "switched on by hand" and keep
    /// it on while the TV answers, and would report "switched to the PC" again at its first check.
    /// </summary>
    public void UseOptions(TvPresenceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = Checked(options);
    }

    private static TvPresenceOptions Checked(TvPresenceOptions options)
    {
        if (options.OffDelay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "OffDelay can't be negative.");
        }
        if (options.MissesBeforeOff < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MissesBeforeOff must be at least 1.");
        }
        return options;
    }

    /// <param name="observation">Result of this check.</param>
    /// <param name="tvModeOn">Whether TV mode is on right now (the user can switch it by hand).</param>
    /// <param name="now">A monotonic clock (e.g. Environment.TickCount64), never wall-clock time.</param>
    public TvPresenceDecision Evaluate(TvObservation observation, bool tvModeOn, TimeSpan now)
    {
        bool answers = observation.Answers;
        if (!answers)
        {
            _misses++;
            if (_misses < _options.MissesBeforeOff)
            {
                return TvPresenceDecision.Nothing;
            }
        }
        else
        {
            _misses = 0;
        }

        PcInput input = answers ? observation.Input : PcInput.NotShown;
        if (input == PcInput.Unknown)
        {
            return TvPresenceDecision.Nothing;
        }

        if (input == PcInput.Shown)
        {
            _goneSince = null;
            bool justSwitched = !_prevShown;
            _prevShown = true;
            bool turnOn = !_wasShown && !tvModeOn;
            _wasShown = true;
            return turnOn || justSwitched ? new TvPresenceDecision(turnOn, justSwitched, null) : TvPresenceDecision.Nothing;
        }

        // The PC isn't on screen (or the TV is off).
        _prevShown = false;
        if (!tvModeOn)
        {
            _wasShown = false;
            _goneSince = null;
            return TvPresenceDecision.Nothing;
        }

        if (!_wasShown && answers)
        {
            // Switched on by hand: leave it on while the TV is on.
            _goneSince = null;
            return TvPresenceDecision.Nothing;
        }

        if (_goneSince is null)
        {
            _goneSince = now;
            return TvPresenceDecision.Nothing;
        }

        if (now - _goneSince.Value >= _options.OffDelay)
        {
            _wasShown = false;
            _goneSince = null;
            return new TvPresenceDecision(false, false, answers ? TvModeOffReason.TvLeftPcInput : TvModeOffReason.TvTurnedOff);
        }

        return TvPresenceDecision.Nothing;
    }
}
