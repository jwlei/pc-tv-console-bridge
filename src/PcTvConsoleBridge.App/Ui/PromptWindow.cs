using System.Windows;
using System.Windows.Controls;
using PcTvConsoleBridge.Core.Geometry;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// A question with a few answers, in the notification style, bottom-right of the desk screen. Doesn't take focus when
/// it appears (the game on the TV keeps it) and stays until answered or closed. Closing it = no answer (ask again later).
/// </summary>
internal sealed class PromptWindow : Window
{
    private bool _answered;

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
        Width = 440;

        var stack = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        stack.Children.Add(new TextBlock { Text = Text.Spaced(title), Style = (Style)FindResource("Heading"), TextWrapping = TextWrapping.Wrap });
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
}
