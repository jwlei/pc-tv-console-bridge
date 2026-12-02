using System.Drawing;
using System.Runtime.InteropServices;
using PcTvConsoleBridge.Core.Settings;
using Forms = System.Windows.Forms;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// The notification-area icon, in the chosen design and theme colors: outline when TV mode is off, lit when on.
/// Any click opens the menu.
/// </summary>
internal sealed partial class TrayIcon : IDisposable
{
    private static readonly Color Light = Color.FromArgb(0xF2, 0xF2, 0xF7);
    private readonly Forms.NotifyIcon _icon;
    private Icon? _on, _off;
    private bool _tvMode;

    public TrayIcon(AppearanceSettings appearance, Action openMenu)
    {
        _icon = new Forms.NotifyIcon { Visible = false, Text = "PC-TV Console Bridge" };
        Apply(appearance);
        _icon.Visible = true;
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button is Forms.MouseButtons.Left or Forms.MouseButtons.Right)
            {
                openMenu();
            }
        };
    }

    /// <summary>Redraws both looks for a new design or theme.</summary>
    public void Apply(AppearanceSettings appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        (Color off, Color on) = Colors(appearance);
        Icon? oldOn = _on, oldOff = _off;
        _on = ToIcon(TrayIconArt.Draw(appearance.TrayIcon, on: true, on));
        _off = ToIcon(TrayIconArt.Draw(appearance.TrayIcon, on: false, off));
        _icon.Icon = _tvMode ? _on : _off;
        Free(oldOn);
        Free(oldOff);
    }

    public void Update(bool tvMode, string tooltip)
    {
        _tvMode = tvMode;
        _icon.Icon = tvMode ? _on : _off;
        _icon.Text = tooltip.Length > 127 ? tooltip[..127] : tooltip;   // Windows' limit
    }

    /// <summary>Off/on colors: one-color themes keep "off" neutral; per-action themes use the off color.</summary>
    public static (Color Off, Color On) Colors(AppearanceSettings a)
    {
        Color on = Theme.ToDrawing(ThemePalette.For(a, NotifyKind.On).Hex);
        Color off = a.Mode == ColorMode.PerAction ? Theme.ToDrawing(ThemePalette.For(a, NotifyKind.Off).Hex) : Light;
        return (off, on);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        Free(_on);
        Free(_off);
    }

    private static Icon ToIcon(Bitmap bmp)
    {
        using (bmp)
        {
            return Icon.FromHandle(bmp.GetHicon());
        }
    }

    private static void Free(Icon? icon)
    {
        if (icon is null)
        {
            return;
        }
        nint h = icon.Handle;
        icon.Dispose();
        DestroyIcon(h);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);
}
