using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// A notification in the loading-screen style, at one of 8 spots of a chosen screen, framed in its theme color. Never
/// takes focus, a click dismisses it, one at a time (a new one replaces the old, like the old tray tips).
/// </summary>
internal sealed partial class ToastWindow : Window, IDisplayOnlyWindow
{
    private bool _closeForGood;

    public void CloseForGood()
    {
        _closeForGood = true;
        Close();
    }

    /// <summary>Reused for every notification: a close request from anyone else only hides it.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_closeForGood)
        {
            e.Cancel = true;
            _timer.Stop();
            Dispatcher.BeginInvoke(Hide);   // after the close request is over (WPF limits a closing window)
            return;
        }
        base.OnClosing(e);
    }

    private static readonly TimeSpan Visible = TimeSpan.FromSeconds(4.5);
    private static readonly Duration Fade = new(TimeSpan.FromMilliseconds(220));
    private readonly System.Windows.Threading.DispatcherTimer _timer = new();

    public ToastWindow()
    {
        InitializeComponent();
        WindowPlacement.MakePassive(this, clickThrough: false);   // also creates the window handle
        System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(this).Handle)?.AddHook(OnMessage);
        _timer.Tick += (_, _) => Dismiss();
        // A click on the card dismisses it (the window never takes focus, so the game or program in front keeps it).
        Card.Cursor = System.Windows.Input.Cursors.Hand;
        Card.ToolTip = Core.Localization.Tr("Click to dismiss");
        Card.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Dismiss();
        };
    }

    private void Dismiss()
    {
        _timer.Stop();
        var fadeOut = new DoubleAnimation(0, Fade);
        fadeOut.Completed += (_, _) =>
        {
            if (!_timer.IsEnabled)   // a new message during the fade keeps the window
            {
                Hide();
            }
        };
        BeginAnimation(OpacityProperty, fadeOut);
    }

    private const double CardWidth = 344, Glow = 18;
    private const int WM_DISPLAYCHANGE = 0x007E, WM_DPICHANGED = 0x02E0;
    private Func<ScreenRect>? _area;
    private double _scale = 1;
    private Core.Settings.NotificationPosition _position;

    /// <param name="area">Asked again whenever the toast is placed: the screens can change while it shows (the TV
    /// turning on and becoming the main display moves every screen's coordinates).</param>
    /// <param name="scale">1 = normal; larger for reading from further away (never wider than the screen).</param>
    public void ShowMessage(string title, string body, Color color, Func<ScreenRect> area, double scale = 1,
        Core.Settings.NotificationPosition position = Core.Settings.NotificationPosition.BottomRight)
    {
        Card.Set(title, body, color);
        _area = area;
        _scale = scale;
        _position = position;
        if (!IsVisible)
        {
            Show();
        }
        Place();

        BeginAnimation(OpacityProperty, new DoubleAnimation(1, Fade));
        Card.RunBar(Visible);
        _timer.Stop();
        _timer.Interval = Visible;
        _timer.Start();
    }

    /// <summary>Sizes and moves the toast to its spot. Moving onto a screen with other scaling makes WPF resize it, so
    /// it measures again and moves again until it stays put (at most 3 times).</summary>
    private void Place()
    {
        if (_area is null)
        {
            return;
        }
        for (int attempt = 0; attempt < 3; attempt++)
        {
            ScreenRect workArea = _area();
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            double maxScale = Math.Max(1, (workArea.Width / dpi * 0.9 - 2 * Glow) / CardWidth);
            double scale = Math.Clamp(_scale, 1, Math.Min(2, maxScale));
            Card.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);
            Width = CardWidth * scale + 2 * Glow;
            UpdateLayout();
            (int w, int h) = WindowPlacement.PixelSize(this);
            (int x, int y) = Core.Settings.NotificationPlacement.Place(_position, workArea, w, h, 8);
            WindowPlacement.MoveTo(this, x, y);
            UpdateLayout();
            if (WindowPlacement.PixelSize(this) == (w, h) && VisualTreeHelper.GetDpi(this).DpiScaleX == dpi)
            {
                return;
            }
        }
    }

    /// <summary>Screens changed while the toast shows: place it again once they have settled.</summary>
    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg is WM_DISPLAYCHANGE or WM_DPICHANGED && IsVisible)
        {
            _ = PlaceAgainSoonAsync();
        }
        return 0;
    }

    private async Task PlaceAgainSoonAsync()
    {
        await Task.Delay(400);
        if (IsVisible)
        {
            Place();
        }
    }
}
