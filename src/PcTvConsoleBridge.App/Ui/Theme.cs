using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>Applies the chosen theme colors to the app's shared resources (menus and windows pick them up live).</summary>
internal static class Theme
{
    public static void Apply(ResourceDictionary resources, AppearanceSettings appearance)
    {
        ArgumentNullException.ThrowIfNull(resources);
        Color accent = ToMedia(ThemePalette.For(appearance, NotifyKind.Info).Hex);
        Color on = ToMedia(ThemePalette.For(appearance, NotifyKind.On).Hex);
        resources["AccentColor"] = accent;
        resources["AccentBrush"] = Frozen(new SolidColorBrush(accent));
        resources["AccentFrameBrush"] = Frozen(new SolidColorBrush(Color.FromArgb(0x73, accent.R, accent.G, accent.B)));
        resources["OnColor"] = on;
        resources["OnBrush"] = Frozen(new SolidColorBrush(on));
    }

    public static Color ToMedia(string hex)
    {
        ArgumentException.ThrowIfNullOrEmpty(hex);
        int v = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public static System.Drawing.Color ToDrawing(string hex)
    {
        Color c = ToMedia(hex);
        return System.Drawing.Color.FromArgb(c.R, c.G, c.B);
    }

    private static SolidColorBrush Frozen(SolidColorBrush b)
    {
        b.Freeze();
        return b;
    }
}
