using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Media.Imaging;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// Draws the ten tray icon designs (<see cref="Core.Settings.TrayIcons"/>) on a 32×32 canvas: "off" is an outline,
/// "on" lights the key part in the theme color. Drawn in code: crisp at any size, no image files to ship.
/// </summary>
internal static class TrayIconArt
{
    private const float Stroke = 2.4f;
    private static readonly Color Background = Color.FromArgb(0x0A, 0x0A, 0x0F);

    public static Bitmap Draw(string style, bool on, Color color, int size = 32)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);
        g.ScaleTransform(size / 32f, size / 32f);
        using var pen = new Pen(color, Stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);
        using var cut = new Pen(Background, Stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var cutFill = new SolidBrush(Background);

        switch (style)
        {
            case "Gamepad":
            {
                using GraphicsPath body = Rounded(3, 9, 26, 15, 7);
                if (on)
                {
                    g.FillPath(fill, body);
                }
                g.DrawPath(pen, body);
                Pen detail = on ? cut : pen;
                Brush dots = on ? cutFill : fill;
                g.DrawLine(detail, 9, 13.5f, 9, 19.5f);
                g.DrawLine(detail, 6, 16.5f, 12, 16.5f);
                g.FillEllipse(dots, 19, 13, 3.6f, 3.6f);
                g.FillEllipse(dots, 22.5f, 16.5f, 3.6f, 3.6f);
                break;
            }
            case "Play":
                if (on)
                {
                    g.FillEllipse(fill, 4, 4, 24, 24);
                }
                g.DrawEllipse(pen, 4, 4, 24, 24);
                using (GraphicsPath tri = Triangle(13, 10.5f, 13, 21.5f, 22, 16))
                {
                    if (on)
                    {
                        g.FillPath(cutFill, tri);
                    }
                    else
                    {
                        g.DrawPath(pen, tri);
                    }
                }
                break;
            case "Bridge":
                if (on)
                {
                    g.FillPie(fill, 5, 9, 22, 26, 180, 180);
                }
                g.DrawArc(pen, 5, 9, 22, 26, 180, 180);
                g.DrawLine(pen, 3, 22, 29, 22);
                g.DrawLine(on ? cut : pen, 11, 13, 11, 22);
                g.DrawLine(on ? cut : pen, 16, 10, 16, 22);
                g.DrawLine(on ? cut : pen, 21, 13, 21, 22);
                g.DrawLine(pen, 7, 22, 7, 27);
                g.DrawLine(pen, 25, 22, 25, 27);
                break;
            case "Cast":
            {
                using var frame = new GraphicsPath();
                frame.AddLine(3, 11, 3, 8);
                frame.AddArc(3, 5, 6, 6, 180, 90);
                frame.AddArc(23, 5, 6, 6, 270, 90);
                frame.AddArc(23, 19, 6, 6, 0, 90);
                frame.AddLine(26, 25, 17, 25);
                g.DrawPath(pen, frame);
                Pen waves = on ? new Pen(color, Stroke + 0.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round } : pen;
                g.DrawArc(waves, -1, 21, 8, 8, 270, 90);
                g.DrawArc(waves, -5, 17, 16, 16, 270, 90);
                g.DrawArc(waves, -9, 13, 24, 24, 270, 90);
                if (on)
                {
                    g.FillEllipse(fill, 1.5f, 23.5f, 3.6f, 3.6f);
                    waves.Dispose();
                }
                break;
            }
            case "Couch":
            {
                using GraphicsPath back = Rounded(6, 8, 20, 10, 3);
                using GraphicsPath seat = Rounded(3, 14, 26, 9, 3);
                if (on)
                {
                    g.FillPath(fill, back);
                    g.FillPath(fill, seat);
                    g.DrawLine(cut, 8, 18.5f, 24, 18.5f);
                }
                g.DrawPath(pen, back);
                g.DrawPath(pen, seat);
                g.DrawLine(pen, 6, 23, 6, 27);
                g.DrawLine(pen, 26, 23, 26, 27);
                break;
            }
            case "Arcade":
            {
                using GraphicsPath box = Rounded(5, 20, 22, 8, 3);
                if (on)
                {
                    g.FillPath(fill, box);
                }
                g.DrawPath(pen, box);
                g.DrawLine(pen, 16, 20, 16, 11);
                if (on)
                {
                    g.FillEllipse(fill, 10.5f, 2.5f, 11, 11);
                }
                g.DrawEllipse(pen, 11, 3, 10, 10);
                break;
            }
            case "Power":
            {
                using var ring = new Pen(color, on ? Stroke + 1.2f : Stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawArc(ring, 5, 6, 22, 22, -55, 290);
                g.DrawLine(ring, 16, 3, 16, 15);
                break;
            }
            case "Duo":
            {
                using GraphicsPath desk = Rounded(2, 10, 12, 9, 2);
                using GraphicsPath tv = Rounded(16, 6, 14, 13, 2);
                g.DrawPath(pen, desk);
                if (on)
                {
                    g.FillPath(fill, tv);
                }
                g.DrawPath(pen, tv);
                g.DrawLine(pen, 5, 24, 11, 24);
                g.DrawLine(pen, 19, 24, 27, 24);
                break;
            }
            case "Live":
            {
                using GraphicsPath screen = Rounded(3, 5, 26, 18, 3.5f);
                g.DrawPath(pen, screen);
                g.DrawLine(pen, 11, 28, 21, 28);
                if (on)
                {
                    using var halo = new SolidBrush(Color.FromArgb(90, color));
                    g.FillEllipse(halo, 9.5f, 7.5f, 13, 13);
                    g.FillEllipse(fill, 12, 10, 8, 8);
                }
                else
                {
                    g.DrawEllipse(pen, 13.5f, 11.5f, 5, 5);
                }
                break;
            }
            default: // "Screen"
            {
                using GraphicsPath screen = Rounded(3, 5, 26, 18, 3.5f);
                if (on)
                {
                    g.FillPath(fill, screen);
                }
                g.DrawPath(pen, screen);
                g.DrawLine(pen, 11, 28, 21, 28);
                break;
            }
        }
        return bmp;
    }

    /// <summary>The same drawing as a WPF image, for previews.</summary>
    public static BitmapSource ToImage(Bitmap bmp)
    {
        ArgumentNullException.ThrowIfNull(bmp);
        using var stream = new System.IO.MemoryStream();
        bmp.Save(stream, ImageFormat.Png);
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static GraphicsPath Rounded(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static GraphicsPath Triangle(float x1, float y1, float x2, float y2, float x3, float y3)
    {
        var p = new GraphicsPath();
        p.AddPolygon(new[] { new PointF(x1, y1), new PointF(x2, y2), new PointF(x3, y3) });
        return p;
    }
}
