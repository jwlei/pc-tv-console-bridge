using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Launchers;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// The loading screen on the TV while the console home starts or comes back after a game (calm, instead of an empty
/// desktop): "LET'S PLAY" with a slow light sweep, a bar that eases towards the time it usually takes (learned,
/// <see cref="LoadingEta"/>), what is happening on the left and the time left on the right.
/// </summary>
internal sealed partial class TvSplashWindow : Window, IDisplayOnlyWindow
{
    private bool _closeForGood;

    public void CloseForGood()
    {
        _closeForGood = true;
        Close();
    }

    /// <summary>Reused for every loading screen: a close request from anyone else only hides it.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_closeForGood)
        {
            e.Cancel = true;
            Dispatcher.BeginInvoke(HideNow);   // after the close request is over (WPF limits a closing window)
            return;
        }
        base.OnClosing(e);
    }

    /// <summary>After the console home's window appears: time for it to draw its first real picture (WPF apps such as
    /// Playnite show a blank white frame first), then the fade.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(700), FadeTime = TimeSpan.FromMilliseconds(450);
    private const double BarFull = 640;   // ProgressPart's width in the XAML

    /// <summary>The sweep: one slow white pass every 5.5 s, 3.6 s across, right to left (as in the design).</summary>
    private static readonly TimeSpan SweepPeriod = TimeSpan.FromSeconds(5.5), SweepTravel = TimeSpan.FromSeconds(3.6);
    private const double SweepFrom = 0.95, SweepTo = -0.95;
    private readonly DispatcherTimer _fade = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
    private readonly DispatcherTimer _progress = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly TranslateTransform _sweepAt = new(SweepFrom, 0);
    private TimeSpan _expected = LoadingEta.DefaultStart;
    private DateTime _fadeStart;
    private Action? _faded;

    public TvSplashWindow()
    {
        InitializeComponent();
        WindowPlacement.MakePassive(this, clickThrough: false);   // a click closes it (it never takes the focus)
        _fade.Tick += (_, _) => FadeStep();
        _progress.Tick += (_, _) => ProgressStep();
        TitleText.Foreground = SweepBrush(_sweepAt);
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
    /// <param name="sub">With <paramref name="progress"/>: what is happening ("Starting Playnite"), left under the bar;
    /// without: a message, centred.</param>
    /// <param name="expected">How long it usually takes: the bar eases to 90 % over this time, then creeps on slowly.</param>
    public bool ShowOn(ScreenRect tv, string title, string sub, bool progress, TimeSpan? expected = null)
    {
        StopFade();
        TitleText.ShowSpaced(title);
        StatusText.Text = Thin(sub);
        SubText.Text = sub;
        ProgressPart.Visibility = progress ? Visibility.Visible : Visibility.Collapsed;
        SubText.Visibility = progress ? Visibility.Collapsed : Visibility.Visible;
        _expected = expected ?? LoadingEta.DefaultStart;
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
        // The bar and the time left follow the clock; the bar fills when the console home appears.
        Bar.BeginAnimation(WidthProperty, null);
        _progressStart = DateTime.UtcNow;
        Bar.Width = 0;
        EtaText.Text = "";
        if (progress)
        {
            ProgressStep();
            _progress.Start();
        }
        else
        {
            _progress.Stop();
        }
        StartSweep();
        return true;
    }

    private DateTime _progressStart;

    private void ProgressStep()
    {
        if (!IsVisible || IsFinishing)
        {
            _progress.Stop();
            return;
        }
        TimeSpan elapsed = DateTime.UtcNow - _progressStart;
        Bar.Width = BarFull * LoadingEta.Progress(elapsed, _expected);
        EtaText.Text = LoadingEta.Remaining(elapsed, _expected);
    }

    /// <summary>The title's light: grey, with a white band (a quarter of the title wide) that the transform moves.</summary>
    private static LinearGradientBrush SweepBrush(TranslateTransform at)
    {
        Color grey = Color.FromRgb(0xA3, 0xA3, 0xB8), light = Color.FromRgb(0xD9, 0xD9, 0xE6);
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0.18),   // a slight slant, like the design's 100° gradient
            SpreadMethod = GradientSpreadMethod.Pad,
            RelativeTransform = at,
        };
        brush.GradientStops.Add(new GradientStop(grey, 0.0));
        brush.GradientStops.Add(new GradientStop(grey, 0.38));
        brush.GradientStops.Add(new GradientStop(light, 0.46));
        brush.GradientStops.Add(new GradientStop(Colors.White, 0.5));
        brush.GradientStops.Add(new GradientStop(light, 0.54));
        brush.GradientStops.Add(new GradientStop(grey, 0.62));
        brush.GradientStops.Add(new GradientStop(grey, 1.0));
        return brush;
    }

    /// <summary>The band glides across (ease in-out), then rests off the title until the next pass.</summary>
    private void StartSweep()
    {
        var glide = new DoubleAnimationUsingKeyFrames { Duration = SweepPeriod, RepeatBehavior = RepeatBehavior.Forever };
        glide.KeyFrames.Add(new DiscreteDoubleKeyFrame(SweepFrom, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        glide.KeyFrames.Add(new EasingDoubleKeyFrame(SweepTo, KeyTime.FromTimeSpan(SweepTravel), new QuadraticEase { EasingMode = EasingMode.EaseInOut }));
        glide.KeyFrames.Add(new DiscreteDoubleKeyFrame(SweepTo, KeyTime.FromTimeSpan(SweepPeriod)));
        _sweepAt.BeginAnimation(TranslateTransform.XProperty, glide);
    }

    /// <summary>Upper case with thin spaces between the letters (WPF has no letter spacing).</summary>
    private static string Thin(string s) => string.Join('\u2009', s.ToUpperInvariant().AsEnumerable());

    /// <summary>The console home is there: fill the bar, give it a moment to draw, then fade out and hide.</summary>
    public void FinishAndFadeOut(Action? hidden = null)
    {
        if (!IsVisible || IsFinishing)
        {
            return;
        }
        IsFinishing = true;
        _faded = hidden;
        _progress.Stop();
        EtaText.Text = Core.Localization.Tr("Ready");
        Bar.BeginAnimation(WidthProperty, new DoubleAnimation(BarFull, new Duration(TimeSpan.FromMilliseconds(250))));
        _fadeStart = DateTime.UtcNow + Settle;
        _fade.Start();
    }

    /// <summary>Hides at once (TV mode off, exit).</summary>
    public void HideNow()
    {
        StopFade();
        _progress.Stop();
        _sweepAt.BeginAnimation(TranslateTransform.XProperty, null);   // no animation runs while it is hidden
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
