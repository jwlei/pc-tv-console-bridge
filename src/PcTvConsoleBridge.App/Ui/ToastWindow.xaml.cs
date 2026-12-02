using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// A notification in the loading-screen style, bottom-right of a chosen screen, framed in its theme color. Never
/// takes focus, clicks go through, one at a time (a new one replaces the old, like the old tray tips).
/// </summary>
internal sealed partial class ToastWindow : Window
{
    private static readonly TimeSpan Visible = TimeSpan.FromSeconds(4.5);
    private static readonly Duration Fade = new(TimeSpan.FromMilliseconds(220));
    private readonly System.Windows.Threading.DispatcherTimer _timer = new();

    public ToastWindow()
    {
        InitializeComponent();
        WindowPlacement.MakePassive(this);
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            var fadeOut = new DoubleAnimation(0, Fade);
            fadeOut.Completed += (_, _) => Hide();
            BeginAnimation(OpacityProperty, fadeOut);
        };
    }

    private const double CardWidth = 344, Glow = 18;

    /// <param name="scale">1 = normal; larger for reading from further away (never wider than the screen).</param>
    public void ShowMessage(string title, string body, Color color, ScreenRect workArea, double scale = 1)
    {
        Card.Set(title, body, color);
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double maxScale = Math.Max(1, (workArea.Width / dpi * 0.9 - 2 * Glow) / CardWidth);
        scale = Math.Clamp(scale, 1, Math.Min(2, maxScale));
        Card.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
        Width = CardWidth * scale + 2 * Glow;
        if (!IsVisible)
        {
            Show();
        }
        UpdateLayout();
        (int w, int h) = WindowPlacement.PixelSize(this);
        WindowPlacement.MoveTo(this, workArea.Right - w - 8, workArea.Bottom - h - 8);

        BeginAnimation(OpacityProperty, new DoubleAnimation(1, Fade));
        Card.RunBar(Visible);
        _timer.Stop();
        _timer.Interval = Visible;
        _timer.Start();
    }
}
