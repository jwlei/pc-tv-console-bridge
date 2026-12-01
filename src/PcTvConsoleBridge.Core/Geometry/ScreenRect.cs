namespace PcTvConsoleBridge.Core.Geometry;

/// <summary>A point in virtual-screen pixels (can be negative for screens left of / above the main one).</summary>
public readonly record struct ScreenPoint(int X, int Y);

/// <summary>A rectangle in virtual-screen pixels; Right and Bottom are exclusive, like Win32 RECT.</summary>
public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    /// <summary>Middle point, rounded down (also for negative coordinates).</summary>
    public ScreenPoint Center => new((Left + Right) >> 1, (Top + Bottom) >> 1);

    public static ScreenRect FromSize(int left, int top, int width, int height) =>
        new(left, top, left + width, top + height);

    public bool Contains(ScreenPoint p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;

    /// <summary>True when this rectangle covers <paramref name="other"/> completely, allowing
    /// <paramref name="tolerance"/> pixels short on each side (borderless-fullscreen windows).</summary>
    public bool Covers(ScreenRect other, int tolerance = 0) =>
        Left <= other.Left + tolerance && Top <= other.Top + tolerance &&
        Right >= other.Right - tolerance && Bottom >= other.Bottom - tolerance;

    /// <summary>A rectangle of (at most) the given size, centred in this one; shrunk to fit.</summary>
    public ScreenRect CenterSized(int width, int height)
    {
        int w = Math.Min(width, Width), h = Math.Min(height, Height);
        return FromSize(Left + (Width - w) / 2, Top + (Height - h) / 2, w, h);
    }
}
