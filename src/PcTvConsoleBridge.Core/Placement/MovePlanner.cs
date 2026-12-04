using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Windows;

namespace PcTvConsoleBridge.Core.Placement;

/// <summary>How to move a window. The platform layer carries it out.</summary>
public abstract record MovePlan
{
    private MovePlan() { }

    /// <summary>Already on that side: nothing to do.</summary>
    public sealed record AlreadyThere : MovePlan;

    /// <summary>Put it at a remembered spot. Minimised windows stay minimised (only their restore spot changes).
    /// Never takes focus.</summary>
    public sealed record Restore(ScreenRect Rect, bool Maximized, bool KeepMinimized) : MovePlan;

    /// <summary>Maximised window: un-maximise, place at <paramref name="Rect"/> on the target screen, maximise again.
    /// (Windows activates a window when it is maximised: don't do it while an overlay is open.)</summary>
    public sealed record Maximize(ScreenRect Rect) : MovePlan;

    /// <summary>Borderless fullscreen window: fill the target screen.</summary>
    public sealed record Fill(ScreenRect Rect) : MovePlan;

    /// <summary>Normal window: centred in the target screen's work area (shrunk to fit).</summary>
    public sealed record Center(ScreenRect Rect) : MovePlan;

    /// <summary>Minimised window going to the desk: only its restore spot moves; it stays minimised.</summary>
    public sealed record SetMinimizedRestore(ScreenRect Rect) : MovePlan;

    public sealed record CannotMove(string Reason) : MovePlan;
}

/// <summary>A planned move plus the placement to remember for the side the window leaves.</summary>
public sealed record MoveResult(Side From, SavedPlacement? SavedForFrom, MovePlan Plan);

public static class MovePlanner
{
    /// <summary>
    /// Move a window to the TV or the desk: remember where it was on the side it leaves, then use its remembered
    /// spot on the other side, or centre/fill it on the TV / main desk screen if there is none yet.
    /// Records the leaving placement in <paramref name="store"/>.
    /// </summary>
    public static MoveResult Plan(WindowInfo w, Side target, ScreenLayout layout, PlacementStore store)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(store);

        Side from = WindowRules.SideOf(w, layout);
        if (from == target)
        {
            return new MoveResult(from, null, new MovePlan.AlreadyThere());
        }
        if (target == Side.Tv && layout.Tv is null)
        {
            return new MoveResult(from, null, new MovePlan.CannotMove("Windows doesn't see the TV"));
        }

        SavedPlacement? leaving = SavedPlacement.Capture(w.RestoreBounds, w.IsMaximized, layout);
        if (leaving is not null && !string.IsNullOrEmpty(w.ExeName))
        {
            store.Remember(w.Handle, w.ExeName, from, leaving);
        }

        SavedPlacement? remembered = store.Find(w.Handle, w.ExeName, target);
        if (remembered?.Resolve(target, layout) is ScreenRect spot)
        {
            return new MoveResult(from, leaving, new MovePlan.Restore(spot, remembered.Maximized, w.IsMinimized));
        }

        DisplayScreen? dest = layout.ScreenFor(target);
        if (dest is null)
        {
            return new MoveResult(from, leaving, new MovePlan.CannotMove("no screen for that side"));
        }

        if (w.IsMinimized)
        {
            // Minimised: only towards the desk (a minimised window on the dark TV would be lost otherwise).
            return target == Side.Desk
                ? new MoveResult(from, leaving, new MovePlan.SetMinimizedRestore(
                    dest.WorkArea.CenterSized(w.RestoreBounds.Width, w.RestoreBounds.Height)))
                : new MoveResult(from, leaving, new MovePlan.CannotMove("minimised"));
        }

        if (w.IsMaximized)
        {
            return new MoveResult(from, leaving, new MovePlan.Maximize(
                dest.WorkArea.CenterSized(w.RestoreBounds.Width, w.RestoreBounds.Height)));
        }

        DisplayScreen? source = layout.ById(w.ScreenId);
        if (source is not null && w.Bounds.Covers(source.Bounds))
        {
            return new MoveResult(from, leaving, new MovePlan.Fill(dest.Bounds));
        }

        return new MoveResult(from, leaving, new MovePlan.Center(dest.WorkArea.CenterSized(w.Bounds.Width, w.Bounds.Height)));
    }

    /// <summary>A window too big for its screen (<see cref="WindowRules.IsTooBigForItsScreen"/>): shrunk into that
    /// screen's work area, centred. Null when Windows doesn't know its screen.</summary>
    public static MovePlan.Center? FitToScreen(WindowInfo w, ScreenLayout layout)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(layout);
        return layout.ById(w.ScreenId) is DisplayScreen screen
            ? new MovePlan.Center(screen.WorkArea.CenterSized(w.Bounds.Width, w.Bounds.Height))
            : null;
    }
}
