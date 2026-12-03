using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>The loading screen on the TV while the console home starts (calm, instead of an empty desktop).</summary>
internal sealed partial class TvSplashWindow : Window
{
    /// <summary>After the console home's window appears: time for it to draw its first real picture (WPF apps such as
    /// Playnite show a blank white frame first), then the fade.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(700), FadeTime = TimeSpan.FromMilliseconds(450);
    private const double BarWidth = 378, BarFull = 420;
    private readonly DispatcherTimer _fade = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
    private DateTime _fadeStart;
    private Action? _faded;

    public TvSplashWindow()
    {
        InitializeComponent();
        WindowPlacement.MakePassive(this, clickThrough: false);   // a click closes it (it never takes the focus)
        _fade.Tick += (_, _) => FadeStep();
        HintText.Text = Core.Localization.Tr("B / \u25CB on the controller, or a click, closes this screen");
        MouseLeftButtonUp += (_, _) =>
        {
            HideNow();
            ClosedByUser?.Invoke(this, EventArgs.Empty);
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                Hidden?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    /// <summary>Hidden for any reason (faded out, TV mode off, closed by the user).</summary>
    public event EventHandler? Hidden;

    /// <summary>Clicked away by the user.</summary>
    public event EventHandler? ClosedByUser;

    public DateTime ShownAt { get; private set; }

    /// <summary>Finishing: the bar is full and the screen is fading out.</summary>
    public bool IsFinishing { get; private set; }

    /// <returns>False when Windows wouldn't put it exactly on the TV (it is then hidden rather than shown across
    /// the desk screens).</returns>
    /// <param name="expected">How long it usually takes: the bar eases to 90 % over this time and waits there.</param>
    public bool ShowOn(ScreenRect tv, string title, string sub, bool progress, TimeSpan? expected = null)
    {
        StopFade();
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
            ? new DoubleAnimation(0, BarWidth, new Duration(expected ?? TimeSpan.FromSeconds(10))) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } }
            : null);
        if (!progress)
        {
            Bar.Width = 0;
        }
        return true;
    }

    /// <summary>The console home is there: fill the bar, give it a moment to draw, then fade out and hide.</summary>
    public void FinishAndFadeOut(Action? hidden = null)
    {
        if (!IsVisible || IsFinishing)
        {
            return;
        }
        IsFinishing = true;
        _faded = hidden;
        Bar.BeginAnimation(WidthProperty, new DoubleAnimation(BarFull, new Duration(TimeSpan.FromMilliseconds(250))));
        _fadeStart = DateTime.UtcNow + Settle;
        _fade.Start();
    }

    /// <summary>Hides at once (TV mode off, exit).</summary>
    public void HideNow()
    {
        StopFade();
        Hide();
    }

    private void FadeStep()
    {
        double t = (DateTime.UtcNow - _fadeStart).TotalMilliseconds / FadeTime.TotalMilliseconds;
        if (t < 0)
        {
            return;   // still settling
        }
        if (t >= 1)
        {
            Action? done = _faded;
            HideNow();
            done?.Invoke();
            return;
        }
        double eased = 1 - Math.Pow(1 - t, 2);
        if (!WindowPlacement.SetAlpha(this, (byte)Math.Round(255 * (1 - eased))) && Content is UIElement picture)
        {
            picture.Opacity = 1 - eased;   // fallback: at least the picture fades (to the dark background)
        }
    }

    private void StopFade()
    {
        _fade.Stop();
        _faded = null;
        IsFinishing = false;
        WindowPlacement.SetAlpha(this, 255);
        if (Content is UIElement picture)
        {
            picture.Opacity = 1;
        }
    }
}
