namespace PcTvConsoleBridge.Core.Settings;

public enum ColorMode
{
    /// <summary>One accent color for everything.</summary>
    OneColor,

    /// <summary>A color per kind of action: something turned on, turned off, information, a problem.</summary>
    PerAction,
}

/// <summary>What a notification is about; picks its color in <see cref="ColorMode.PerAction"/>.</summary>
public enum NotifyKind
{
    Info,
    On,
    Off,
    Warning,
}

public sealed record AppearanceSettings
{
    public ColorMode Mode { get; init; } = ColorMode.OneColor;

    /// <summary>Accent in <see cref="ColorMode.OneColor"/>; information messages in <see cref="ColorMode.PerAction"/>.</summary>
    public string Accent { get; init; } = ThemePalette.Default;

    public string OnColor { get; init; } = "Sage";
    public string OffColor { get; init; } = "Coral";

    /// <summary>Tray icon design, one of <see cref="TrayIcons.Names"/>.</summary>
    public string TrayIcon { get; init; } = TrayIcons.Default;

    /// <summary>How big notifications are (bigger = readable from further away).</summary>
    public NotificationSize NotificationSize { get; init; } = NotificationSize.Normal;

    /// <summary>Where on the screen notifications appear (8 spots around the edge).</summary>
    public NotificationPosition NotificationPosition { get; init; } = NotificationPosition.BottomRight;

    /// <summary>Which screen shows notifications: "" = the desk screen, <see cref="NotificationPlacement.FollowMouse"/>
    /// = the screen with the mouse, else a screen's hardware ID (falls back to the desk screen when it's not connected).</summary>
    public string NotificationScreen { get; init; } = "";
}

/// <summary>The 8 spots around the screen's edge, in reading order (the middle is left out).</summary>
public enum NotificationPosition
{
    TopLeft,
    Top,
    TopRight,
    Left,
    Right,
    BottomLeft,
    Bottom,
    BottomRight,
}

public static class NotificationPlacement
{
    public const string FollowMouse = "mouse";

    /// <summary>Top-left corner for a <paramref name="width"/>×<paramref name="height"/> notification in the work area,
    /// <paramref name="margin"/> pixels from the edges it sits against.</summary>
    public static (int X, int Y) Place(NotificationPosition position, Geometry.ScreenRect area, int width, int height, int margin)
    {
        int left = area.Left + margin, right = area.Right - width - margin;
        int top = area.Top + margin, bottom = area.Bottom - height - margin;
        int centerX = area.Left + (area.Width - width) / 2, centerY = area.Top + (area.Height - height) / 2;
        return position switch
        {
            NotificationPosition.TopLeft => (left, top),
            NotificationPosition.Top => (centerX, top),
            NotificationPosition.TopRight => (right, top),
            NotificationPosition.Left => (left, centerY),
            NotificationPosition.Right => (right, centerY),
            NotificationPosition.BottomLeft => (left, bottom),
            NotificationPosition.Bottom => (centerX, bottom),
            _ => (right, bottom),
        };
    }
}

public enum NotificationSize
{
    Normal,
    Large,
    ExtraLarge,
}

public static class NotificationSizes
{
    public static readonly IReadOnlyList<(NotificationSize Size, string Label, string Hint)> All =
    [
        (NotificationSize.Normal, "Normal", "At the desk"),
        (NotificationSize.Large, "Large", "1.5× · across a room"),
        (NotificationSize.ExtraLarge, "Extra large", "2× · from the couch"),
    ];

    /// <summary>How much bigger than normal (text, frame and glow scale together).</summary>
    public static double Scale(NotificationSize size) => size switch
    {
        NotificationSize.Large => 1.5,
        NotificationSize.ExtraLarge => 2.0,
        _ => 1.0,
    };
}

/// <summary>The tray icon designs. Each has an "off" (outline) and an "on" (lit, in the theme color) look.</summary>
public static class TrayIcons
{
    public const string Default = "Screen";

    public static readonly IReadOnlyList<(string Name, string Description)> All =
    [
        ("Screen", "A TV on its stand; the screen lights up"),
        ("Gamepad", "A controller; the body fills in"),
        ("Play", "A play button in a ring; the ring fills"),
        ("Bridge", "An arch over a deck: the PC-TV bridge"),
        ("Cast", "A screen corner with waves; the waves light up"),
        ("Couch", "A sofa: couch gaming"),
        ("Arcade", "An arcade stick; the ball lights up"),
        ("Power", "A power symbol; the ring lights up"),
        ("Duo", "Desk screen and TV side by side; the TV lights up"),
        ("Live", "A screen with a dot; the dot glows when TV mode is on"),
    ];

    public static IEnumerable<string> Names => All.Select(i => i.Name);

    public static bool IsKnown(string? name) => All.Any(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A named color of the palette.</summary>
public sealed record ThemeColor(string Name, string Hex);

/// <summary>
/// Ten muted colors that sit well on the dark loading-screen background (#0A0A0F). "Silver" is the original,
/// uncolored look.
/// </summary>
public static class ThemePalette
{
    public const string Default = "Silver";

    /// <summary>Problems always use this, so they stand out whatever the theme.</summary>
    public const string WarningColor = "Amber";

    public static readonly IReadOnlyList<ThemeColor> Colors =
    [
        new("Silver", "#C9C9D6"),
        new("Magenta", "#C46BA6"),
        new("Rose", "#D98695"),
        new("Coral", "#D9907A"),
        new("Amber", "#D4A866"),
        new("Sage", "#8FB996"),
        new("Teal", "#5FB3A8"),
        new("Sky", "#78A9D6"),
        new("Indigo", "#8C8CE0"),
        new("Lavender", "#B39DDB"),
    ];

    public static bool IsKnown(string? name) => Find(name) is not null;

    /// <summary>The color with that name (any case), or null.</summary>
    public static ThemeColor? Find(string? name) =>
        Colors.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The color for a notification (and its frame) of this kind. Unknown names fall back to Silver.</summary>
    public static ThemeColor For(AppearanceSettings appearance, NotifyKind kind)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        string name = (appearance.Mode, kind) switch
        {
            (_, NotifyKind.Warning) when appearance.Mode == ColorMode.PerAction => WarningColor,
            (ColorMode.PerAction, NotifyKind.On) => appearance.OnColor,
            (ColorMode.PerAction, NotifyKind.Off) => appearance.OffColor,
            _ => appearance.Accent,
        };
        return Find(name) ?? Find(Default)!;
    }
}
