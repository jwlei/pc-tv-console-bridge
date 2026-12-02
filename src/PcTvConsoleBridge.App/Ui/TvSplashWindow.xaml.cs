using System.Windows;
using System.Windows.Media.Animation;
using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>The loading screen on the TV while the console home starts (calm, instead of an empty desktop).</summary>
internal sealed partial class TvSplashWindow : Window
{
    public TvSplashWindow()
    {
        InitializeComponent();
        WindowPlacement.MakePassive(this);
    }

    public DateTime ShownAt { get; private set; }

    public void ShowOn(ScreenRect tv, string title, string sub, bool progress)
    {
        TitleText.Text = Text.Spaced(title);
        SubText.Text = sub;
        if (!IsVisible)
        {
            Show();
            ShownAt = DateTime.UtcNow;
        }
        WindowPlacement.SetBounds(this, tv);
        // Eases towards 90 % over ~10 s and waits there; finishes when the console home appears.
        Bar.BeginAnimation(WidthProperty, progress
            ? new DoubleAnimation(0, 378, new Duration(TimeSpan.FromSeconds(10))) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } }
            : null);
        if (!progress)
        {
            Bar.Width = 0;
        }
    }
}
