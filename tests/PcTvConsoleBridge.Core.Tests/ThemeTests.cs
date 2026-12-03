using System.Globalization;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.Core.Tests;

public class ThemeTests
{
    [Fact]
    public void Palette_has_ten_distinct_colors_including_muted_magenta()
    {
        Assert.Equal(10, ThemePalette.Colors.Count);
        Assert.Equal(10, ThemePalette.Colors.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(10, ThemePalette.Colors.Select(c => c.Hex).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.NotNull(ThemePalette.Find("magenta"));
    }

    [Fact]
    public void Every_color_is_readable_on_the_dark_background_and_not_garish()
    {
        foreach (ThemeColor c in ThemePalette.Colors)
        {
            Assert.Matches("^#[0-9A-F]{6}$", c.Hex);
            (double r, double g, double b) = Rgb(c.Hex);
            // Contrast against #0A0A0F at least 4.5:1 (WCAG AA for text).
            double contrast = (Luminance(r, g, b) + 0.05) / (Luminance(0x0A, 0x0A, 0x0F) + 0.05);
            Assert.True(contrast >= 4.5, $"{c.Name} contrast {contrast:F1}");
            // Muted: saturation (HSL) at most 60 %.
            double max = Math.Max(r, Math.Max(g, b)) / 255, min = Math.Min(r, Math.Min(g, b)) / 255, l = (max + min) / 2;
            double s = max == min ? 0 : (max - min) / (1 - Math.Abs(2 * l - 1));
            Assert.True(s <= 0.60, $"{c.Name} saturation {s:P0}");
        }
    }

    [Fact]
    public void One_color_mode_uses_the_accent_for_everything()
    {
        var a = new AppearanceSettings { Mode = ColorMode.OneColor, Accent = "Magenta" };
        foreach (NotifyKind k in Enum.GetValues<NotifyKind>())
        {
            Assert.Equal("Magenta", ThemePalette.For(a, k).Name);
        }
    }

    [Fact]
    public void Per_action_mode_colors_on_off_info_and_warnings()
    {
        var a = new AppearanceSettings { Mode = ColorMode.PerAction, Accent = "Sky", OnColor = "Teal", OffColor = "Rose" };
        Assert.Equal("Teal", ThemePalette.For(a, NotifyKind.On).Name);
        Assert.Equal("Rose", ThemePalette.For(a, NotifyKind.Off).Name);
        Assert.Equal("Sky", ThemePalette.For(a, NotifyKind.Info).Name);
        Assert.Equal(ThemePalette.WarningColor, ThemePalette.For(a, NotifyKind.Warning).Name);
    }

    [Fact]
    public void Unknown_color_falls_back_to_silver_and_is_reported()
    {
        var a = new AppearanceSettings { Accent = "Neon" };
        Assert.Equal(ThemePalette.Default, ThemePalette.For(a, NotifyKind.Info).Name);
        Assert.NotEmpty(SettingsValidator.Validate(new AppSettings { Appearance = a }));
    }

    [Fact]
    public void There_are_ten_tray_icons_and_unknown_ones_are_reported()
    {
        Assert.Equal(10, TrayIcons.All.Count);
        Assert.Equal(10, TrayIcons.Names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.True(TrayIcons.IsKnown(TrayIcons.Default));
        Assert.NotEmpty(SettingsValidator.Validate(new AppSettings { Appearance = new AppearanceSettings { TrayIcon = "Nope" } }));
    }

    private static (double R, double G, double B) Rgb(string hex) =>
        (int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
         int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
         int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static double Luminance(double r, double g, double b)
    {
        static double Lin(double c)
        {
            c /= 255;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(r) + 0.7152 * Lin(g) + 0.0722 * Lin(b);
    }
}

public class NotificationSizeTests
{
    [Theory]
    [InlineData(NotificationPosition.TopLeft, 108, 58)]
    [InlineData(NotificationPosition.Top, 1010, 58)]
    [InlineData(NotificationPosition.TopRight, 1912, 58)]
    [InlineData(NotificationPosition.Left, 108, 500)]
    [InlineData(NotificationPosition.Right, 1912, 500)]
    [InlineData(NotificationPosition.BottomLeft, 108, 942)]
    [InlineData(NotificationPosition.Bottom, 1010, 942)]
    [InlineData(NotificationPosition.BottomRight, 1912, 942)]
    public void Notifications_sit_in_the_chosen_spot_inside_the_work_area(NotificationPosition p, int x, int y)
    {
        // Work area 100,50 .. 2100,1050; notification 180×100; 8 px from the edges.
        Assert.Equal((x, y), NotificationPlacement.Place(p, new Geometry.ScreenRect(100, 50, 2100, 1050), 180, 100, 8));
    }

    [Fact]
    public void Default_spot_is_bottom_right_of_the_desk_screen()
    {
        var a = new AppearanceSettings();
        Assert.Equal(NotificationPosition.BottomRight, a.NotificationPosition);
        Assert.Equal("", a.NotificationScreen);
        Assert.Equal(8, Enum.GetValues<NotificationPosition>().Length);
    }

    [Fact]
    public void Sizes_grow_and_unknown_values_are_rejected()
    {
        Assert.Equal(1.0, NotificationSizes.Scale(NotificationSize.Normal));
        Assert.Equal(1.5, NotificationSizes.Scale(NotificationSize.Large));
        Assert.Equal(2.0, NotificationSizes.Scale(NotificationSize.ExtraLarge));
        Assert.Equal(Enum.GetValues<NotificationSize>().Length, NotificationSizes.All.Count);
        Assert.Empty(SettingsValidator.Validate(new AppSettings { Appearance = new AppearanceSettings { NotificationSize = NotificationSize.ExtraLarge } }));
        Assert.NotEmpty(SettingsValidator.Validate(new AppSettings { Appearance = new AppearanceSettings { NotificationSize = (NotificationSize)7 } }));
    }

    [Fact]
    public void Size_survives_a_save_and_load()
    {
        string file = Path.Combine(Path.GetTempPath(), $"pctv-size-{Guid.NewGuid():N}.json");
        try
        {
            var store = new JsonFileStore<AppSettings>(file);
            store.Save(new AppSettings { Appearance = new AppearanceSettings { NotificationSize = NotificationSize.Large } });
            Assert.Equal(NotificationSize.Large, store.Load().Value.Appearance.NotificationSize);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
