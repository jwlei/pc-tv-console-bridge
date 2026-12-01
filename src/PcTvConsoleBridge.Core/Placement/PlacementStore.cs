using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.Core.Placement;

/// <summary>
/// A remembered window position, stored as "which screen (hardware ID) + where on that screen", so it survives
/// Windows renumbering or rearranging the screens.
/// </summary>
public sealed record SavedPlacement(string ScreenId, int OffsetX, int OffsetY, int Width, int Height, bool Maximized)
{
    /// <summary>Captures a window's normal (restore) position. Null when its centre isn't on any known screen.</summary>
    public static SavedPlacement? Capture(ScreenRect restoreBounds, bool maximized, ScreenLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (restoreBounds.Width <= 0 || restoreBounds.Height <= 0)
        {
            return null;
        }
        DisplayScreen? screen = layout.At(restoreBounds.Center);
        if (screen is null || string.IsNullOrEmpty(screen.HardwareId))
        {
            return null;
        }
        return new SavedPlacement(screen.HardwareId, restoreBounds.Left - screen.Bounds.Left,
            restoreBounds.Top - screen.Bounds.Top, restoreBounds.Width, restoreBounds.Height, maximized);
    }

    /// <summary>
    /// Where this placement puts a window now: on its screen, shrunk to fit and kept inside it. Null when it was
    /// saved for the other side, or its screen isn't connected.
    /// </summary>
    public ScreenRect? Resolve(Side side, ScreenLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if ((side == Side.Tv) != layout.IsTv(ScreenId))
        {
            return null;
        }
        DisplayScreen? screen = layout.ById(ScreenId);
        if (screen is null || Width <= 0 || Height <= 0)
        {
            return null;
        }
        ScreenRect b = screen.Bounds;
        int w = Math.Min(Width, b.Width), h = Math.Min(Height, b.Height);
        int l = Math.Max(b.Left, Math.Min(b.Left + OffsetX, b.Right - w));
        int t = Math.Max(b.Top, Math.Min(b.Top + OffsetY, b.Bottom - h));
        return ScreenRect.FromSize(l, t, w, h);
    }
}

/// <summary>
/// Remembered positions, one per side (TV / desk): per open window, and per program so the next window of the same
/// program (e.g. an emulator next time) lands in the same spot. Thread-safe.
/// </summary>
public sealed class PlacementStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(nint Handle, Side Side), SavedPlacement> _byWindow = [];
    private readonly Dictionary<(string Exe, Side Side), SavedPlacement> _byProgram = [];

    /// <summary>Raised when a per-program placement changes (the caller saves them to disk).</summary>
    public event EventHandler? ProgramPlacementsChanged;

    public void Remember(nint handle, string exeName, Side side, SavedPlacement placement)
    {
        ArgumentException.ThrowIfNullOrEmpty(exeName);
        ArgumentNullException.ThrowIfNull(placement);
        bool changed;
        lock (_lock)
        {
            _byWindow[(handle, side)] = placement;
            var key = (exeName.ToLowerInvariant(), side);
            changed = !_byProgram.TryGetValue(key, out SavedPlacement? old) || old != placement;
            _byProgram[key] = placement;
        }
        if (changed)
        {
            ProgramPlacementsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>This window's spot for that side, else its program's.</summary>
    public SavedPlacement? Find(nint handle, string exeName, Side side)
    {
        lock (_lock)
        {
            if (_byWindow.TryGetValue((handle, side), out SavedPlacement? p))
            {
                return p;
            }
            return !string.IsNullOrEmpty(exeName) && _byProgram.TryGetValue((exeName.ToLowerInvariant(), side), out p) ? p : null;
        }
    }

    /// <summary>The window closed: forget its own spots (its program's stay).</summary>
    public void ForgetWindow(nint handle)
    {
        lock (_lock)
        {
            _byWindow.Remove((handle, Side.Tv));
            _byWindow.Remove((handle, Side.Desk));
        }
    }

    /// <summary>Per-program placements for saving, keyed "exe|tv" / "exe|desk".</summary>
    public IReadOnlyDictionary<string, SavedPlacement> ExportPrograms()
    {
        lock (_lock)
        {
            return _byProgram.ToDictionary(kv => Key(kv.Key.Exe, kv.Key.Side), kv => kv.Value, StringComparer.Ordinal);
        }
    }

    /// <summary>Loads saved per-program placements; malformed keys or values are skipped.</summary>
    public void ImportPrograms(IReadOnlyDictionary<string, SavedPlacement> saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        lock (_lock)
        {
            foreach ((string key, SavedPlacement value) in saved)
            {
                int bar = key.LastIndexOf('|');
                if (bar <= 0 || value is null || string.IsNullOrEmpty(value.ScreenId) || value.Width <= 0 || value.Height <= 0)
                {
                    continue;
                }
                Side? side = key[(bar + 1)..] switch { "tv" => Side.Tv, "desk" => Side.Desk, _ => null };
                if (side is not null)
                {
                    _byProgram[(key[..bar].ToLowerInvariant(), side.Value)] = value;
                }
            }
        }
    }

    private static string Key(string exe, Side side) => exe + "|" + (side == Side.Tv ? "tv" : "desk");
}
