using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>"--render-ui &lt;folder&gt;": renders the app's windows to PNG files without showing them (design checks and
/// README pictures). Nothing appears on screen.</summary>
internal static class UiSnapshots
{
    public static void Save(string folder, ResourceDictionary resources)
    {
        System.IO.Directory.CreateDirectory(folder);
        var magenta = new AppearanceSettings { Mode = ColorMode.OneColor, Accent = "Magenta", TrayIcon = "Gamepad" };
        var perAction = new AppearanceSettings { Mode = ColorMode.PerAction, Accent = "Sky", OnColor = "Sage", OffColor = "Coral", TrayIcon = "Screen" };

        foreach ((string name, AppearanceSettings a) in new[] { ("appearance-magenta", magenta), ("appearance-per-action", perAction) })
        {
            Theme.Apply(resources, a);
            SettingsPage[] pages = [new("Actions", () => new UIElement()), new("Appearance", () => new AppearancePage(a, _ => { }, _ => { }))];
            Snapshot(new SettingsWindow(pages, "Appearance"), System.IO.Path.Combine(folder, name + ".png"));
        }

        // Actions: the owner-like setup (Android TV + Playnite) and a minimal one (ping only, no console home).
        Theme.Apply(resources, magenta);
        foreach ((string name, TvDetection detection, string? home) in new[]
                 {
                     ("actions-android-playnite", TvDetection.AndroidTvAdb, (string?)"Playnite"),
                     ("actions-ping-no-home", TvDetection.PingOnly, null),
                 })
        {
            SettingsPage[] pages = [new("Actions", () => new ActionsPage(new ActionSettings(), detection, home, _ => { })), new("Appearance", () => new UIElement())];
            Snapshot(new SettingsWindow(pages, "Actions"), System.IO.Path.Combine(folder, name + ".png"));
        }

        Theme.Apply(resources, magenta);
        var menu = new TrayMenuWindow("TV mode on · TV is showing the PC",
        [
            new("TV mode", () => { }, true, Hint: Core.Input.Hotkey.Parse("Alt+Shift+Oem102")!.Display),
            new("Mouse lock", () => { }, false, Hint: "Alt+Shift+Z"),
            new("Keep TV game active", () => { }, true),
            new("Sound follows windows", () => { }, true),
            MenuEntry.Divider,
            new("Open log", () => { }),
            new("Appearance…", () => { }, Hint: "Theme colors and tray icon"),
            new("Settings…", () => { }, Hint: "Coming in a later version", Enabled: false),
            MenuEntry.Divider,
            new("Exit", () => { }),
        ]);
        Render(Detach(menu), double.NaN, System.IO.Path.Combine(folder, "tray-menu.png"));
        menu.Close();

        var splash = new TvSplashWindow();
        splash.TitleText.Text = Text.Spaced("Let's play");
        splash.SubText.Text = "Starting Playnite";
        splash.Bar.Width = 240;
        var splashContent = (UIElement)splash.Content;
        splash.Content = null;
        var frame = new System.Windows.Controls.Border { Width = 960, Height = 540, Background = (Brush)resources["BackgroundBrush"], Child = splashContent };
        Render(frame, 960, System.IO.Path.Combine(folder, "tv-splash.png"));
        splash.Close();

        var card = new ToastCard { Width = 344, Margin = new Thickness(18) };
        card.Set("TV mode on", "Games from your libraries go to the TV.", Theme.ToMedia(ThemePalette.Find("Magenta")!.Hex));
        card.StillBar(0.6);
        Render(card, 380, System.IO.Path.Combine(folder, "toast.png"));
    }

    /// <summary>A whole settings window, full height (no scrolling), without showing it.</summary>
    private static void Snapshot(SettingsWindow w, string path)
    {
        w.Scroll.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
        Render(Detach(w), 1100, path);
        w.Close();
    }

    private static UIElement Detach(Window w)
    {
        var content = (UIElement)w.Content;
        w.Content = null;
        return content;
    }

    private static void Render(UIElement element, double width, string path)
    {
        var host = new System.Windows.Controls.Border { Background = new SolidColorBrush(Color.FromRgb(0x30, 0x30, 0x38)), Child = element };
        host.Measure(new Size(double.IsNaN(width) ? double.PositiveInfinity : width, double.PositiveInfinity));
        Size size = host.DesiredSize;
        host.Arrange(new Rect(size));
        host.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var file = System.IO.File.Create(path);
        png.Save(file);
    }
}
