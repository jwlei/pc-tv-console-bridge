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

    /// <returns>False when Windows wouldn't put it exactly on the TV (it is then hidden rather than shown across
    /// the desk screens).</returns>
    /// <param name="expected">How long it usually takes: the bar eases to 90 % over this time and waits there.</param>
    public bool ShowOn(ScreenRect tv, string title, string sub, bool progress, TimeSpan? expected = null)
    {
        TitleText.Text = Text.Spaced(title);
        SubText.Text = sub;
        // Placed on the TV before it becomes visible, so it never shows at the wrong size or place.
        if (!WindowPlacement.SetBounds(this, tv))
        {
            Hide();
            return false;
        }
        if (!IsVisible)
        {
            Show();
            ShownAt = DateTime.UtcNow;
            if (!WindowPlacement.SetBounds(this, tv))
            {
                Hide();
                return false;
            }
        }
        // Eases towards 90 % over the expected time and waits there; finishes when the console home appears.
        Bar.BeginAnimation(WidthProperty, progress
            ? new DoubleAnimation(0, 378, new Duration(expected ?? TimeSpan.FromSeconds(10))) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } }
            : null);
        if (!progress)
        {
            Bar.Width = 0;
        }
        return true;
    }
}
