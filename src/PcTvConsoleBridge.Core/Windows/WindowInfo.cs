using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.Core.Windows;

/// <summary>A snapshot of one top-level window: everything the rules need, read once by the platform layer.</summary>
public sealed record WindowInfo
{
    public nint Handle { get; init; }
    public int ProcessId { get; init; }

    /// <summary>Full path of the program, e.g. D:\Games\Foo\foo.exe. Empty when it can't be read (admin process).</summary>
    public string ExePath { get; init; } = "";

    public string Title { get; init; } = "";
    public string ClassName { get; init; } = "";

    public bool IsVisible { get; init; }
    public bool IsToolWindow { get; init; }

    /// <summary>Owned windows are dialogs/popups of another window.</summary>
    public bool HasOwner { get; init; }

    /// <summary>Hidden by Windows itself (other virtual desktop, suspended app).</summary>
    public bool IsCloaked { get; init; }

    public bool IsMinimized { get; init; }

    /// <summary>Shown maximised, or minimised and will restore to maximised.</summary>
    public bool IsMaximized { get; init; }

    public bool IsTopmost { get; init; }
    public bool IsLayered { get; init; }

    /// <summary>Where the window is now.</summary>
    public ScreenRect Bounds { get; init; }

    /// <summary>Where the window goes when restored (its normal position), also known while minimised or maximised.</summary>
    public ScreenRect RestoreBounds { get; init; }

    /// <summary>Hardware ID of the screen the window is on (nearest screen).</summary>
    public string? ScreenId { get; init; }

    /// <summary>File name of the program, lower case, e.g. "foo.exe".</summary>
    public string ExeName => ExeNameOf(ExePath);

    /// <summary>A normal application window: visible, not a tool window, not a dialog owned by another window.</summary>
    public bool IsMainWindow => IsVisible && !IsToolWindow && !HasOwner;

    public static string ExeNameOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int cut = path.LastIndexOfAny(['\\', '/']);
        return path[(cut + 1)..].ToLowerInvariant();
    }
}
