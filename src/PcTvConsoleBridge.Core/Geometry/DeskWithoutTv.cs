namespace PcTvConsoleBridge.Core.Geometry;

/// <summary>
/// Windows' main display is the screen at 0,0. When the TV holds that place and leaves the layout, one of the desk
/// screens has to take it over in the same change: Windows refuses a layout without a screen at 0,0.
/// </summary>
public static class DeskWithoutTv
{
    /// <summary>How far to shift every remaining screen (subtract it from their positions). Zero when one of them is
    /// already at 0,0, so the TV wasn't the main display.</summary>
    /// <param name="others">The screens that stay: hardware ID (null when unknown) and position.</param>
    /// <param name="deskMain">The desk's main display from before the TV took over; when it isn't known or not
    /// connected, the screen nearest to where the TV was.</param>
    public static ScreenPoint Shift(IReadOnlyList<(string? Id, ScreenPoint Position)> others, string? deskMain)
    {
        ArgumentNullException.ThrowIfNull(others);
        if (others.Count == 0 || others.Any(o => o.Position is { X: 0, Y: 0 }))
        {
            return default;
        }
        foreach ((string? id, ScreenPoint position) in others)
        {
            if (id is not null && string.Equals(id, deskMain, StringComparison.OrdinalIgnoreCase))
            {
                return position;
            }
        }
        return others.MinBy(o => (long)Math.Abs(o.Position.X) + Math.Abs(o.Position.Y)).Position;
    }
}
