namespace PcTvConsoleBridge.Core.Geometry;

/// <summary>
/// After the app changes the displays (TV as main display, desk screens off, HDR), Windows keeps rearranging the
/// screens for a moment after the call returns: the TV can be missing, not yet the main display, or in its old place
/// in the screen list. Anything placed on "the TV" in that moment lands on the wrong screen (Playnite reads the TV's
/// position in the list once, at start). Feed this the screens every few hundred ms: it says when they are ready.
/// </summary>
public sealed class ScreenSettle
{
    /// <summary>How long the screen list must stay the same before it counts as settled.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(750);

    private readonly string _tvHardwareId;
    private readonly bool _tvMustBeMain;
    private string? _last;
    private TimeSpan _sameSince;

    /// <param name="tvMustBeMain">The change made the TV Windows' main display (or turned the others off).</param>
    public ScreenSettle(string tvHardwareId, bool tvMustBeMain)
    {
        ArgumentNullException.ThrowIfNull(tvHardwareId);
        _tvHardwareId = tvHardwareId;
        _tvMustBeMain = tvMustBeMain;
    }

    /// <summary>True when the TV is there (as the main display if it must be) and the screens, in Windows' order,
    /// haven't changed for <see cref="Quiet"/>.</summary>
    public bool Update(IReadOnlyList<DisplayScreen> screens, TimeSpan now)
    {
        ArgumentNullException.ThrowIfNull(screens);
        string current = string.Join('|', screens.Select(s => $"{s.HardwareId}@{s.Bounds}{(s.IsPrimary ? "*" : "")}"));
        if (current != _last)
        {
            _last = current;
            _sameSince = now;
        }
        DisplayScreen? tv = screens.FirstOrDefault(s => string.Equals(s.HardwareId, _tvHardwareId, StringComparison.OrdinalIgnoreCase));
        if (tv is null || (_tvMustBeMain && !tv.IsPrimary))
        {
            return false;
        }
        return now - _sameSince >= Quiet;
    }
}
