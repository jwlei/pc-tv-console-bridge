namespace PcTvConsoleBridge.Core.Geometry;

/// <summary>One connected screen, identified by its hardware ID (e.g. "ABC1234" from MONITOR\ABC1234\{...}).
/// Never identified by Windows' DISPLAYn names: Windows reshuffles those when displays change.</summary>
public sealed record DisplayScreen(string HardwareId, ScreenRect Bounds, ScreenRect WorkArea, bool IsPrimary = false);

/// <summary>Which side of the setup something is on.</summary>
public enum Side
{
    Desk,
    Tv,
}

/// <summary>The screens connected right now, plus which one is the TV and which is the main desk screen.</summary>
public sealed class ScreenLayout
{
    private readonly IReadOnlyList<DisplayScreen> _screens;

    public ScreenLayout(IReadOnlyList<DisplayScreen> screens, string tvHardwareId, string? deskMainHardwareId)
    {
        ArgumentNullException.ThrowIfNull(screens);
        _screens = screens;
        Tv = ById(tvHardwareId);
        // Main desk screen: the chosen one; else Windows' main display (if it isn't the TV); else any other screen.
        DeskMain = (deskMainHardwareId is null ? null : ById(deskMainHardwareId))
                   ?? screens.FirstOrDefault(s => s.IsPrimary && s != Tv)
                   ?? screens.FirstOrDefault(s => s != Tv);
    }

    public IReadOnlyList<DisplayScreen> Screens => _screens;

    /// <summary>The TV, or null when Windows doesn't see it right now.</summary>
    public DisplayScreen? Tv { get; }

    /// <summary>Where windows go back to by default; null only when the TV is the only screen.</summary>
    public DisplayScreen? DeskMain { get; }

    public DisplayScreen? ById(string? hardwareId) =>
        string.IsNullOrEmpty(hardwareId)
            ? null
            : _screens.FirstOrDefault(s => string.Equals(s.HardwareId, hardwareId, StringComparison.OrdinalIgnoreCase));

    public DisplayScreen? At(ScreenPoint p) => _screens.FirstOrDefault(s => s.Bounds.Contains(p));

    public bool IsTv(string? hardwareId) =>
        Tv is not null && string.Equals(Tv.HardwareId, hardwareId, StringComparison.OrdinalIgnoreCase);

    public DisplayScreen? ScreenFor(Side side) => side == Side.Tv ? Tv : DeskMain;

    /// <summary>The box around every screen except the TV (where the mouse lock keeps the mouse). Null when the TV
    /// is the only screen.</summary>
    public ScreenRect? DeskBounds
    {
        get
        {
            var desk = _screens.Where(s => s != Tv).ToList();
            if (desk.Count == 0)
            {
                return null;
            }
            return new ScreenRect(desk.Min(s => s.Bounds.Left), desk.Min(s => s.Bounds.Top),
                desk.Max(s => s.Bounds.Right), desk.Max(s => s.Bounds.Bottom));
        }
    }
}
