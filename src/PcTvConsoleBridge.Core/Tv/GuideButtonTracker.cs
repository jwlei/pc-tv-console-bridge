namespace PcTvConsoleBridge.Core.Tv;

public enum GuideEvent
{
    None,
    Pressed,
    Held,
}

/// <summary>
/// Turns the Guide button's raw up/down state (polled ~10× a second) into presses and holds.
/// Without hold detection a press counts the moment the button goes down (fastest). With it, holding for
/// <see cref="HoldTime"/> is a hold (once), and a press counts when the button is released before that.
/// Presses/holds closer together than the cooldown count once.
/// </summary>
public sealed class GuideButtonTracker
{
    public static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(1);

    private readonly TimeSpan _cooldown;
    private bool _wasDown;
    private bool _heldFired;
    private TimeSpan? _downAt;
    private TimeSpan? _lastEvent;

    /// <param name="cooldown">Default 3 s.</param>
    public GuideButtonTracker(TimeSpan? cooldown = null) => _cooldown = cooldown ?? TimeSpan.FromSeconds(3);

    public GuideEvent Update(bool down, TimeSpan now, bool detectHold = false)
    {
        GuideEvent result = GuideEvent.None;
        if (down && !_wasDown)
        {
            _downAt = now;
            _heldFired = false;
            if (!detectHold)
            {
                result = Fire(GuideEvent.Pressed, now);
            }
        }
        else if (down && detectHold && !_heldFired && _downAt is TimeSpan at && now - at >= HoldTime)
        {
            _heldFired = true;
            result = Fire(GuideEvent.Held, now);
        }
        else if (!down && _wasDown && detectHold && !_heldFired)
        {
            result = Fire(GuideEvent.Pressed, now);
        }
        _wasDown = down;
        return result;
    }

    private GuideEvent Fire(GuideEvent e, TimeSpan now)
    {
        if (_lastEvent is TimeSpan last && now - last <= _cooldown)
        {
            return GuideEvent.None;
        }
        _lastEvent = now;
        return e;
    }
}
