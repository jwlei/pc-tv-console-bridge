using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace PcTvConsoleBridge.App.Ui;

internal sealed partial class ToastCard : UserControl
{
    public ToastCard() => InitializeComponent();

    /// <summary>Shows a message in a color: the frame and glow around the card, the dot and the time bar.</summary>
    public void Set(string title, string body, Color color)
    {
        TitleText.Text = Text.Spaced(title);
        BodyText.Text = body;
        // Screen readers read the notification out when it appears.
        System.Windows.Automation.AutomationProperties.SetName(this, $"{title}. {body}");
        System.Windows.Automation.AutomationProperties.SetLiveSetting(this, System.Windows.Automation.AutomationLiveSetting.Assertive);
        (System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(this)
            ?? System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(this))
            ?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);
        var solid = new SolidColorBrush(color);
        solid.Freeze();
        Frame.BorderBrush = new SolidColorBrush(Color.FromArgb(0x99, color.R, color.G, color.B));
        Frame.Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 0, Color = color, Opacity = 0.38 };
        Dot.Fill = solid;
        Bar.Background = solid;
        Bar.Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 0, Color = color, Opacity = 0.5 };
    }

    /// <summary>The time bar shrinks from full to nothing over <paramref name="duration"/>.</summary>
    public void RunBar(TimeSpan duration)
    {
        UpdateLayout();
        double full = Math.Max(0, ActualWidth - 40);
        Bar.BeginAnimation(WidthProperty, new DoubleAnimation(full, 0, new System.Windows.Duration(duration)));
    }

    /// <summary>A still bar for previews.</summary>
    public void StillBar(double fraction)
    {
        Bar.BeginAnimation(WidthProperty, null);
        Bar.Width = Math.Max(0, (Width is double w && !double.IsNaN(w) ? w : 340) - 40) * fraction;
    }
}
