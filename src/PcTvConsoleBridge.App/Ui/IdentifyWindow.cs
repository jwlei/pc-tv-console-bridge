using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Platform.Screens;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>"Identify screens": a large label on every screen for 3 seconds (its hardware ID), like Windows' own.</summary>
internal sealed class IdentifyWindow : Window
{
    private IdentifyWindow(string text)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Content = new Viewbox
        {
            Child = new Border
            {
                Background = (Brush)Application.Current.FindResource("BackgroundBrush"),
                BorderBrush = (Brush)Application.Current.FindResource("AccentFrameBrush"),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(40, 20, 40, 20),
                Child = new TextBlock
                {
                    Text = text,
                    FontFamily = (FontFamily)Application.Current.FindResource("HeadingFont"),
                    FontWeight = FontWeights.Bold,
                    FontSize = 48,
                    Foreground = (Brush)Application.Current.FindResource("TextBrush"),
                    TextAlignment = TextAlignment.Center,
                },
            },
        };
        WindowPlacement.MakePassive(this);
    }

    public static void ShowAll(ScreenSnapshot screens)
    {
        ArgumentNullException.ThrowIfNull(screens);
        var shown = new List<Window>();
        foreach (ScreenDetails s in screens.Screens)
        {
            var w = new IdentifyWindow($"{s.Screen.HardwareId}\n{s.Screen.Bounds.Width}×{s.Screen.Bounds.Height}");
            ScreenRect b = s.Screen.Bounds;
            ScreenRect box = b.CenterSized(b.Width / 3, b.Height / 4);
            if (WindowPlacement.SetBounds(w, box))
            {
                w.Show();
                WindowPlacement.SetBounds(w, box);
                shown.Add(w);
            }
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            foreach (Window w in shown)
            {
                w.Close();
            }
        };
        timer.Start();
    }
}
