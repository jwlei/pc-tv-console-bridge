using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PcTvConsoleBridge.App.Ui.Pages;
using PcTvConsoleBridge.Core;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>"--render-ui &lt;folder&gt;": renders the app's windows to PNG files without showing them (design checks and
/// README pictures). Nothing appears on screen. Uses sample settings, not the user's.</summary>
internal static class UiSnapshots
{
    public static void Save(string folder, ResourceDictionary resources)
    {
        System.IO.Directory.CreateDirectory(folder);
        var sample = new AppSettings
        {
            Tv = new TvSettings { Detection = TvDetection.AndroidTvAdb, Host = "living-room-tv", AdbPath = @"C:\platform-tools\adb.exe",
                                  AdbInputSetting = "vendor_tv_input_current", PcInputId = "15" },
            Launcher = new LauncherSettings { Kind = LauncherKind.Playnite },
            Games = new GameSettings { LauncherExes = ["kartlauncher.exe"], NoFullResolutionExes = ["strategy.exe"], TvMainExes = ["racer.exe"] },
            Appearance = new AppearanceSettings { Mode = ColorMode.OneColor, Accent = "Magenta", TrayIcon = "Gamepad" },
        };
        Theme.Apply(resources, sample.Appearance);
        var draft = new SettingsDraft(sample);
        AppPaths paths = AppPaths.ForCurrentUser();
        SettingsPage[] pages =
        [
            new("General", ["Hotkeys:"], () => new GeneralPage(draft, () => { }, (_, _) => { })),
            new("Games", ["Games:"], () => new GamesPage(draft)),
            new("TV", ["TV:"], () => new TvPage(draft)),
            new("Sound", ["Sound:"], () => new SoundPage(draft)),
            new("Console home", ["Launcher:"], () => new ConsoleHomePage(draft)),
            new("Actions", ["Actions:"], () => new ActionsPage(sample.Actions, sample.Tv.Detection, "Playnite", _ => { })),
            new("Controller", [], () => new ControllerPage(draft, () => { })),
            new("Appearance", ["Appearance:"], () => LoadingScreensPage.WithAppearance(
                new AppearancePage(sample.Appearance, _ => { }, _ => { }), new LoadingScreensPage(draft))),
            new("Report a bug", [], () => new ReportBugPage(draft, paths, new SupportCallbacks(_ => "", _ => "", _ => Task.FromResult(""))), AtBottom: true),
        ];
        foreach (SettingsPage p in pages)
        {
            var w = new SettingsWindow(pages, p.Name, draft, _ => true);
            w.Scroll.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
            Render(Detach(w), 1100, System.IO.Path.Combine(folder, "settings-" + p.Name.ToLowerInvariant().Replace(' ', '-') + ".png"));
            w.Close();
        }

        // Searching: settings from every page that match "notifcation" (with a typo).
        var search = new SettingsWindow(pages, "TV", draft, _ => true);
        search.SearchBox.Text = "notifcation";
        search.Scroll.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
        Render(Detach(search), 1100, System.IO.Path.Combine(folder, "settings-search.png"));
        search.Close();

        // The other console homes.
        foreach ((string name, LauncherSettings launcher) in new[]
        {
            ("steam", new LauncherSettings { Kind = LauncherKind.SteamBigPicture }),
            ("custom", new LauncherSettings { Kind = LauncherKind.Custom, Custom = new CustomLauncherSettings
            {
                Name = "Big Box", ExePath = @"C:\LaunchBox\BigBox.exe", Arguments = ["--fullscreen", "C:\\My Games\\list.xml"],
            } }),
        })
        {
            var homeDraft = new SettingsDraft(sample with { Launcher = launcher });
            var hw = new SettingsWindow([new("Console home", ["Launcher:"], () => new ConsoleHomePage(homeDraft))], "Console home", homeDraft, _ => true);
            hw.Scroll.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled;
            Render(Detach(hw), 1100, System.IO.Path.Combine(folder, $"settings-console-home-{name}.png"));
            hw.Close();
        }

        // A page with a problem (ping detection without an address) shows the banner.
        var broken = new SettingsDraft(sample with { Tv = sample.Tv with { Detection = TvDetection.PingOnly, Host = "" } });
        var bw = new SettingsWindow([new("TV", ["TV:"], () => new TvPage(broken))], "TV", broken, _ => true);
        Render(Detach(bw), 1100, System.IO.Path.Combine(folder, "settings-tv-problem.png"));
        bw.Close();

        var setup = new SetupWindow(new SettingsDraft(new AppSettings()), new AppSettings(), paths, _ => true);
        Render(Detach(setup), 900, System.IO.Path.Combine(folder, "setup-welcome.png"));
        foreach ((int step, string name) in new[] { (2, "setup-step.png"), (4, "setup-done.png") })
        {
            var more = new SetupWindow(new SettingsDraft(new AppSettings()), new AppSettings(), paths, _ => true);
            more.ShowForPicture(step, 1);
            Render(Detach(more), 900, System.IO.Path.Combine(folder, name));
            more.Close();
        }
        setup.Close();

        var menu = new TrayMenuWindow("TV mode on · TV is showing the PC · checked 2 s ago",
        [
            new("TV mode", () => { }, true, Hint: "Ctrl+Alt+Shift+T"),
            new("Mouse lock", () => { }, false, Hint: "Alt+Shift+Z"),
            new("Keep TV game active", () => { }, true),
            new("Sound follows windows", () => { }, true),
            new("Pause", () => { }, false, Hint: "Stop watching for now (e.g. while streaming)"),
            MenuEntry.Divider,
            new("Open log", () => { }),
            new("Settings…", () => { }, Hint: "Or double-click the tray icon"),
            new("Report a bug…", () => { }),
            MenuEntry.Divider,
            new("Exit", () => { }),
        ], "Xbox button, 3 min ago: a game is running, console home left alone");
        Render(Detach(menu), double.NaN, System.IO.Path.Combine(folder, "tray-menu.png"));
        menu.Close();

        var splash = new TvSplashWindow();
        splash.TitleText.Text = Text.Spaced("Let's play");
        splash.StatusText.Text = string.Join(' ', "STARTING PLAYNITE".AsEnumerable());
        splash.EtaText.Text = "About 4 s left";
        splash.Bar.Width = 290;
        var splashContent = (UIElement)splash.Content;
        splash.Content = null;
        var frame = new System.Windows.Controls.Border { Width = 960, Height = 540, Background = (Brush)resources["BackgroundBrush"], Child = splashContent };
        Render(frame, 960, System.IO.Path.Combine(folder, "tv-splash.png"));
        splash.Close();

        var card = new ToastCard { Width = 344, Margin = new Thickness(18) };
        card.Set("TV mode on", "Games from your libraries go to the TV.", Theme.ToMedia(ThemePalette.Find("Magenta")!.Hex));
        card.StillBar(0.6);
        Render(card, 380, System.IO.Path.Combine(folder, "toast.png"));

        // Extra large, scaled the way ToastWindow does it.
        double scale = NotificationSizes.Scale(NotificationSize.ExtraLarge);
        var big = new ToastCard { Width = 344, Margin = new Thickness(18), LayoutTransform = new ScaleTransform(scale, scale) };
        big.Set("TV mode on", "Games from your libraries go to the TV.", Theme.ToMedia(ThemePalette.Find("Magenta")!.Hex));
        big.StillBar(0.6);
        Render(big, 344 * scale + 36, System.IO.Path.Combine(folder, "toast-extra-large.png"));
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
