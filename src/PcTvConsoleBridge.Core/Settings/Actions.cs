namespace PcTvConsoleBridge.Core.Settings;

/// <summary>Something that happened, which the user can attach actions to.</summary>
public enum ActionTrigger
{
    TvSwitchedToPc,
    TvLeftPc,
    TvTurnedOff,
    XboxButton,
    XboxButtonHeld,
}

public enum TvModeAction
{
    NoChange,
    TurnOn,
    TurnOff,
    Toggle,
}

public enum HomeAction
{
    Nothing,
    Open,
    CloseToBackground,
}

public enum MouseLockAction
{
    NoChange,
    Lock,
    Unlock,
}

/// <summary>What to do when one trigger happens.</summary>
public sealed record TriggerActions
{
    public TvModeAction TvMode { get; init; } = TvModeAction.NoChange;
    public HomeAction Home { get; init; } = HomeAction.Nothing;

    /// <summary>Open the console home only with a controller connected (so watching a movie isn't disturbed).</summary>
    public bool OnlyWithController { get; init; }

    /// <summary>Never open the console home over a running game.</summary>
    public bool NotOverGame { get; init; } = true;

    /// <summary>Xbox button: do nothing at all while the TV is off.</summary>
    public bool OnlyWhenTvOn { get; init; } = true;

    public MouseLockAction MouseLock { get; init; } = MouseLockAction.NoChange;

    /// <summary>Xbox button: when the TV isn't showing the PC (off or another input), wake it and switch it to the PC.
    /// The rest then follows from "TV switches to the PC".</summary>
    public bool WakeTv { get; init; }
}

/// <summary>The user's actions per trigger. The defaults are the behaviour of the original script.</summary>
public sealed record ActionSettings
{
    public TriggerActions TvSwitchedToPc { get; init; } = new() { TvMode = TvModeAction.TurnOn, Home = HomeAction.Open, OnlyWithController = true };
    public TriggerActions TvLeftPc { get; init; } = new() { TvMode = TvModeAction.TurnOff, Home = HomeAction.CloseToBackground };
    public TriggerActions TvTurnedOff { get; init; } = new() { TvMode = TvModeAction.TurnOff, Home = HomeAction.CloseToBackground };
    public TriggerActions XboxButton { get; init; } = new() { TvMode = TvModeAction.TurnOn, Home = HomeAction.Open };
    public TriggerActions XboxButtonHeld { get; init; } = new();

    public TriggerActions For(ActionTrigger t) => t switch
    {
        ActionTrigger.TvSwitchedToPc => TvSwitchedToPc,
        ActionTrigger.TvLeftPc => TvLeftPc,
        ActionTrigger.TvTurnedOff => TvTurnedOff,
        ActionTrigger.XboxButton => XboxButton,
        _ => XboxButtonHeld,
    };

    public ActionSettings With(ActionTrigger t, TriggerActions a) => t switch
    {
        ActionTrigger.TvSwitchedToPc => this with { TvSwitchedToPc = a },
        ActionTrigger.TvLeftPc => this with { TvLeftPc = a },
        ActionTrigger.TvTurnedOff => this with { TvTurnedOff = a },
        ActionTrigger.XboxButton => this with { XboxButton = a },
        _ => this with { XboxButtonHeld = a },
    };

    /// <summary>The Xbox button only waits for "held" when something is attached to holding it; otherwise a press
    /// acts the moment it goes down.</summary>
    public bool UsesHold => XboxButtonHeld.TvMode != TvModeAction.NoChange || XboxButtonHeld.Home != HomeAction.Nothing ||
                            XboxButtonHeld.MouseLock != MouseLockAction.NoChange || XboxButtonHeld.WakeTv;
}

/// <summary>How a trigger is described to the user, and which TV detection methods can notice it at all.</summary>
public sealed record TriggerInfo(ActionTrigger Trigger, string Title, string Description, IReadOnlyList<TvDetection> Detections)
{
    /// <summary>Can this trigger happen with the user's detection method?</summary>
    public bool AvailableWith(TvDetection d) => Detections.Contains(d);

    /// <summary>All triggers, in the order the Behaviour page shows them. Adding one here adds it to the page.</summary>
    public static readonly IReadOnlyList<TriggerInfo> All =
    [
        new(ActionTrigger.TvSwitchedToPc, "TV switches to the PC",
            "The TV starts showing the PC. With ping-only or HDMI-CEC detection: the TV turns on.",
            [TvDetection.AndroidTvAdb, TvDetection.Roku, TvDetection.LgWebOs, TvDetection.PingOnly, TvDetection.Cec]),
        new(ActionTrigger.TvLeftPc, "TV switches to another input",
            "The TV stays on but shows something else. Needs Android TV, Roku or LG detection.",
            [TvDetection.AndroidTvAdb, TvDetection.Roku, TvDetection.LgWebOs]),
        new(ActionTrigger.TvTurnedOff, "TV turns off",
            "The TV turns off or stops answering on the network.",
            [TvDetection.AndroidTvAdb, TvDetection.Roku, TvDetection.LgWebOs, TvDetection.PingOnly, TvDetection.Cec]),
        new(ActionTrigger.XboxButton, "Xbox / PS button",
            "A short press of the Xbox button, or the PS button on a PlayStation controller.",
            [.. Enum.GetValues<TvDetection>()]),
        new(ActionTrigger.XboxButtonHeld, "Xbox / PS button held",
            "Holding the button for a second. While something is set here, a short press acts when you let go.",
            [.. Enum.GetValues<TvDetection>()]),
    ];

    public static TriggerInfo Of(ActionTrigger t) => All.First(i => i.Trigger == t);
}

/// <summary>Which choices make sense for each trigger (the Behaviour page only offers these).</summary>
public static class TriggerChoices
{
    public static IReadOnlyList<TvModeAction> TvMode(ActionTrigger t) => t switch
    {
        ActionTrigger.TvSwitchedToPc => [TvModeAction.TurnOn, TvModeAction.NoChange],
        ActionTrigger.TvLeftPc or ActionTrigger.TvTurnedOff => [TvModeAction.TurnOff, TvModeAction.NoChange],
        _ => [TvModeAction.TurnOn, TvModeAction.Toggle, TvModeAction.TurnOff, TvModeAction.NoChange],
    };

    public static IReadOnlyList<HomeAction> Home(ActionTrigger t) => t switch
    {
        ActionTrigger.TvSwitchedToPc => [HomeAction.Open, HomeAction.Nothing],
        ActionTrigger.TvLeftPc or ActionTrigger.TvTurnedOff => [HomeAction.CloseToBackground, HomeAction.Nothing],
        _ => [HomeAction.Open, HomeAction.CloseToBackground, HomeAction.Nothing],
    };

    public static bool IsXbox(ActionTrigger t) => t is ActionTrigger.XboxButton or ActionTrigger.XboxButtonHeld;

    public static bool IsValid(ActionTrigger t, TriggerActions a) =>
        TvMode(t).Contains(a.TvMode) && Home(t).Contains(a.Home) && (!a.WakeTv || IsXbox(t));
}

/// <summary>What the app should do now.</summary>
/// <param name="CloseHomeAfterGame">The console home should go to the tray, but a game runs (closing it would stop its
/// playtime count): it goes when the game has ended.</param>
public sealed record ActionPlan(bool? SetTvMode, bool OpenHome, bool CloseHome, bool? SetMouseLock, string Reason, bool WakeTv = false,
    bool CloseHomeAfterGame = false)
{
    public static ActionPlan Nothing(string reason) => new(null, false, false, null, reason);

    /// <summary>The plan changes something (for the controller's short rumble: "button recognised").</summary>
    public bool DoesSomething => SetTvMode is not null || OpenHome || CloseHome || CloseHomeAfterGame || SetMouseLock is not null || WakeTv;

    /// <summary>Everything decided, in one line for the log and the tray menu, e.g. "TV mode on · console home to the
    /// front", or "no controller connected, console home not opened" (the reason says why nothing happened).</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (SetTvMode is bool on)
            {
                parts.Add(on ? "TV mode on" : "TV mode off");
            }
            if (SetMouseLock is bool locked)
            {
                parts.Add(locked ? "mouse locked" : "mouse unlocked");
            }
            if (!(parts.Count > 0 && Reason == NoHomeAction))
            {
                parts.Add(!DoesSomething && Reason == NoHomeAction ? "nothing to do" : Reason);
            }
            return string.Join(" · ", parts);
        }
    }

    /// <summary>The reason when the console home isn't part of the plan.</summary>
    public const string NoHomeAction = "no console home action";
}

/// <summary>The situation when a trigger happens.</summary>
/// <param name="TvShowsPc">The TV is known to show the PC right now (detection says so).</param>
public readonly record struct ActionContext(
    bool TvModeOn, bool TvAnswers, bool ControllerConnected, bool GameRunning, bool GameOnTv, bool HomeConfigured, bool TvShowsPc = false,
    bool TvInputKnown = false)
{
    /// <summary>For TV switches, a game on the TV blocks the console home; for the Xbox button any running game does
    /// (the original script's rules).</summary>
    public bool GameBlocks(ActionTrigger t) => t == ActionTrigger.TvSwitchedToPc ? GameOnTv : GameRunning;
}

public static class ActionPlanner
{
    public static ActionPlan Plan(ActionTrigger trigger, TriggerActions a, ActionContext c)
    {
        ArgumentNullException.ThrowIfNull(a);
        // Like a console: the button turns the TV on and onto the PC; "TV switches to the PC" does the rest. When the
        // detection knows the TV's input, that decides (TV mode can still be on for a few seconds after the TV left the
        // PC); otherwise TV mode being off is the best guess.
        if (TriggerChoices.IsXbox(trigger) && a.WakeTv && !c.TvShowsPc && (c.TvInputKnown || !c.TvModeOn))
        {
            return new ActionPlan(null, false, false, null, "waking the TV and switching it to the PC", WakeTv: true);
        }
        if (TriggerChoices.IsXbox(trigger) && a.OnlyWhenTvOn && !c.TvModeOn && !c.TvAnswers)
        {
            return ActionPlan.Nothing("TV is off, nothing done");
        }

        bool? tvMode = a.TvMode switch
        {
            TvModeAction.TurnOn when !c.TvModeOn => true,
            TvModeAction.TurnOff when c.TvModeOn => false,
            TvModeAction.Toggle => !c.TvModeOn,
            _ => null,
        };
        bool? mouse = a.MouseLock switch
        {
            MouseLockAction.Lock => true,
            MouseLockAction.Unlock => false,
            _ => null,
        };

        bool open = false, close = false, closeAfterGame = false;
        string reason;
        if (!c.HomeConfigured || a.Home == HomeAction.Nothing)
        {
            reason = ActionPlan.NoHomeAction;
        }
        else if (a.Home == HomeAction.Open)
        {
            if (a.NotOverGame && c.GameBlocks(trigger))
            {
                reason = "a game is running, console home left alone";
            }
            else if (a.OnlyWithController && !c.ControllerConnected)
            {
                reason = "no controller connected, console home not opened";
            }
            else
            {
                open = true;
                reason = "console home to the front";
            }
        }
        else if (c.GameRunning)
        {
            closeAfterGame = true;
            reason = "console home left open while a game runs, to the tray when it ends";
        }
        else
        {
            close = true;
            reason = "console home to the tray";
        }
        return new ActionPlan(tvMode, open, close, mouse, reason, CloseHomeAfterGame: closeAfterGame);
    }
}
