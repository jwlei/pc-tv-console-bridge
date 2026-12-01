using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// The notification-area icon: a small TV outline, filled when TV mode is on. Any click opens the menu.
/// Drawn at start-up, so there is no icon file to ship.
/// </summary>
internal sealed partial class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Icon _on, _off;

    public TrayIcon(Action openMenu)
    {
        _on = Draw(filled: true);
        _off = Draw(filled: false);
        _icon = new Forms.NotifyIcon { Icon = _off, Visible = true, Text = "PC-TV Console Bridge" };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button is Forms.MouseButtons.Left or Forms.MouseButtons.Right)
            {
                openMenu();
            }
        };
    }

    public void Update(bool tvMode, string tooltip)
    {
        _icon.Icon = tvMode ? _on : _off;
        _icon.Text = tooltip.Length > 127 ? tooltip[..127] : tooltip;   // Windows' limit
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        Free(_on);
        Free(_off);
    }

    private static Icon Draw(bool filled)
    {
        const int size = 32;
        using var bmp = new Bitmap(size, size);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            var light = Color.FromArgb(0xF2, 0xF2, 0xF7);
            using var pen = new Pen(light, 2.6f);
            using GraphicsPath screen = Rounded(new RectangleF(3, 5, 26, 18), 3.5f);
            if (filled)
            {
                using var fill = new SolidBrush(light);
                g.FillPath(fill, screen);
            }
            g.DrawPath(pen, screen);
            g.DrawLine(pen, 11, 28, 21, 28);   // stand
        }
        nint h = bmp.GetHicon();
        return Icon.FromHandle(h);
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static void Free(Icon icon)
    {
        nint h = icon.Handle;
        icon.Dispose();
        DestroyIcon(h);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);
}
