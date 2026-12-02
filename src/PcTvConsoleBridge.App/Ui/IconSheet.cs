using System.Drawing;
using System.Drawing.Imaging;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>"--icon-sheet &lt;file.png&gt;": draws every tray icon, off and on, in a few theme colors, on the app's
/// dark background — for checking the designs and for the README.</summary>
internal static class IconSheet
{
    public static void Save(string path)
    {
        string[] colors = ["Silver", "Magenta", "Teal", "Amber"];
        const int cell = 64, pad = 16, label = 22;
        int rows = TrayIcons.All.Count;
        int width = pad + 110 + colors.Length * (cell * 2 + pad) + pad;
        int height = pad + label + rows * (cell + pad) + pad;
        using var bmp = new Bitmap(width, height);
        using Graphics g = Graphics.FromImage(bmp);
        g.Clear(Color.FromArgb(0x0A, 0x0A, 0x0F));
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        using var font = new Font("Segoe UI", 10);
        using var muted = new SolidBrush(Color.FromArgb(0x9A, 0x9A, 0xAE));
        for (int c = 0; c < colors.Length; c++)
        {
            g.DrawString($"{colors[c]}: off / on", font, muted, pad + 110 + c * (cell * 2 + pad), pad);
        }
        for (int r = 0; r < rows; r++)
        {
            string name = TrayIcons.All[r].Name;
            int y = pad + label + r * (cell + pad);
            g.DrawString(name, font, muted, pad, y + cell / 2 - 8);
            for (int c = 0; c < colors.Length; c++)
            {
                Color color = Theme.ToDrawing(ThemePalette.Find(colors[c])!.Hex);
                Color off = Color.FromArgb(0xF2, 0xF2, 0xF7);
                int x = pad + 110 + c * (cell * 2 + pad);
                using (Bitmap i = TrayIconArt.Draw(name, false, off, cell))
                {
                    g.DrawImage(i, x, y);
                }
                using (Bitmap i = TrayIconArt.Draw(name, true, color, cell))
                {
                    g.DrawImage(i, x + cell, y);
                }
            }
        }
        bmp.Save(path, ImageFormat.Png);
    }
}
