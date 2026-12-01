namespace PcTvConsoleBridge.Core.Tv;

/// <summary>What the Xbox (Guide) button should do.</summary>
public sealed record GuideDecision(bool TurnTvModeOn, bool OpenConsoleHome, string Reason);

/// <summary>When the console home (Playnite, Steam Big Picture, …) opens by itself.</summary>
public static class ConsoleHomeRules
{
    /// <summary>
    /// The TV just switched to the PC: open the console home only when a controller is on (so watching a movie
    /// isn't disturbed, unless the user turned that rule off) and no game is on the TV.
    /// </summary>
    public static bool OpenOnSwitchToPc(bool controllerConnected, bool gameOnTv, bool requireController = true) =>
        !gameOnTv && (controllerConnected || !requireController);

    /// <summary>
    /// The Xbox button means "I'm at the TV": TV mode on and the console home in front, but never over a running
    /// game, and nothing at all when the TV is off. <paramref name="tvAnswers"/> is only asked when TV mode is off.
    /// </summary>
    public static GuideDecision OnGuidePressed(bool tvModeOn, Func<bool> tvAnswers, bool gameRunning)
    {
        ArgumentNullException.ThrowIfNull(tvAnswers);
        if (!tvModeOn && !tvAnswers())
        {
            return new GuideDecision(false, false, "TV is off, nothing done");
        }
        return gameRunning
            ? new GuideDecision(!tvModeOn, false, "a game is running, console home left alone")
            : new GuideDecision(!tvModeOn, true, "console home to the front");
    }
}

/// <summary>Turns the Guide button's raw up/down state (polled ~10× a second) into single presses.</summary>
public sealed class GuideButtonTracker
{
    private readonly TimeSpan _cooldown;
    private bool _wasDown;
    private TimeSpan? _lastPress;

    /// <param name="cooldown">Presses closer together than this count once (default 3 s).</param>
    public GuideButtonTracker(TimeSpan? cooldown = null) => _cooldown = cooldown ?? TimeSpan.FromSeconds(3);

    /// <summary>True once per press (on the way down), not while held, and not again within the cooldown.</summary>
    public bool Update(bool down, TimeSpan now)
    {
        bool pressed = down && !_wasDown && (_lastPress is null || now - _lastPress.Value > _cooldown);
        if (pressed)
        {
            _lastPress = now;
        }
        _wasDown = down;
        return pressed;
    }
}
