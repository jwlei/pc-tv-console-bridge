using System.Windows;
using System.Windows.Controls;
using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// A question with a few answers, in the notification style: bottom-right of the desk screen without taking focus
/// (<see cref="ShowAt"/>), in the middle of the TV, focused, to answer with the controller (<see cref="ShowOnTv"/>), or
/// over the window it belongs to, which waits for the answer (<see cref="ShowOver"/>).
/// Stays until answered or closed. Closing it (B / ○ on the TV) = no answer (ask again later).
/// </summary>
internal sealed class PromptWindow : Window
{
    private const double BaseWidth = 440;
    private bool _answered;
    private Button? _firstButton;

    public PromptWindow(string title, string body, IReadOnlyList<(string Text, Action Pick)> answers, Action? noAnswer = null)
    {
        ArgumentNullException.ThrowIfNull(answers);
        var kit = new UiKit(this);
        Title = title;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.Height;
        Width = BaseWidth;

        var stack = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        stack.Children.Add(new TextBlock { Style = (Style)FindResource("Heading"), TextWrapping = TextWrapping.Wrap }.ShowSpaced(title));
        stack.Children.Add(new TextBlock { Text = body, Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) });
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        foreach ((string text, Action pick) in answers)
        {
            Button b = kit.SmallButton(text, () =>
            {
                _answered = true;
                Close();
                pick();
            });
            b.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(b);
            _firstButton ??= b;
        }
        stack.Children.Add(buttons);
        Content = new Border { Style = (Style)FindResource("Panel"), Margin = new Thickness(16), Child = stack };
        Closed += (_, _) =>
        {
            if (!_answered)
            {
                noAnswer?.Invoke();
            }
        };
    }

    /// <summary>Shows it bottom-right of <paramref name="workArea"/> (physical pixels).</summary>
    public void ShowAt(ScreenRect workArea)
    {
        Show();
        UpdateLayout();
        (int w, int h) = WindowPlacement.PixelSize(this);
        WindowPlacement.MoveTo(this, workArea.Right - w - 8, workArea.Bottom - h - 8);
    }

    /// <summary>Shows it over <paramref name="owner"/> (null = in the middle of the screen) and returns once it is answered or closed. The first answer has the
    /// focus, so put the careful one first.</summary>
    public void ShowOver(Window? owner)
    {
        Owner = owner;
        WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        ShowActivated = true;
        Loaded += (_, _) => _firstButton?.Focus();
        ShowDialog();
    }

    /// <summary>
    /// Shows it in the middle of the TV, in front and focused on the first answer, so the player answers with the
    /// controller (D-pad, A; B = later). <paramref name="scale"/> enlarges it for reading from the couch.
    /// </summary>
    public void ShowOnTv(ScreenRect tv, double scale)
    {
        if (scale > 1 && Content is FrameworkElement content)
        {
            content.LayoutTransform = new System.Windows.Media.ScaleTransform(scale, scale);
            Width = BaseWidth * scale;
        }
        ShowActivated = true;
        // Onto the TV while still hidden: the TV's scaling differs from the desk's, and WPF resizes a window when it
        // changes screens. Then centred once it has its TV size (measured again until it stays put).
        WindowPlacement.MoveTo(this, tv.Left + tv.Width / 3, tv.Top + tv.Height / 3);
        Show();
        for (int attempt = 0; attempt < 3; attempt++)
        {
            UpdateLayout();
            (int w, int h) = WindowPlacement.PixelSize(this);
            WindowPlacement.MoveTo(this, tv.Left + (tv.Width - w) / 2, tv.Top + (tv.Height - h) / 2);
            UpdateLayout();
            if (WindowPlacement.PixelSize(this) == (w, h))
            {
                break;
            }
        }
        Platform.Windows.WindowCommands.Activate(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        _firstButton?.Focus();
    }
}
