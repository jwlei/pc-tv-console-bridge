using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PcTvConsoleBridge.Core.Settings;
using PcTvConsoleBridge.Core.Tv;
using PcTvConsoleBridge.Platform.Tv;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// "Learn PC input": two snapshots of the TV — on the PC, then on another input — compared to find what tells the PC
/// apart (see <see cref="TvInputLearning"/>). Read-only on the TV. Returns the result when the user keeps it.
/// </summary>
internal sealed class LearnInputWindow : Window
{
    private readonly TvSettings _tv;
    private readonly UiKit _kit;
    private readonly StackPanel _body = new();
    private TvSnapshot? _onPc;
    private LearnedInput? _result;

    private LearnInputWindow(TvSettings tv)
    {
        _tv = tv;
        _kit = new UiKit(this);
        Title = "Learn PC input";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var frame = new Border { Style = (Style)FindResource("Panel"), Margin = new Thickness(16), Padding = new Thickness(24, 20, 24, 20), Child = _body };
        frame.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        };
        Content = frame;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
        Step1();
    }

    public static LearnedInput? Run(Window? owner, TvSettings tv)
    {
        var w = new LearnInputWindow(tv) { Owner = owner };
        w.ShowDialog();
        return w._result;
    }

    private void Header(string step)
    {
        _body.Children.Clear();
        _body.Children.Add(new TextBlock { Text = Text.Spaced("Learn PC input"), Style = (Style)FindResource("Heading"), FontSize = 13 });
        _body.Children.Add(_kit.Muted(step, 11, new Thickness(0, 4, 0, 12)));
    }

    private void Buttons(params Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        foreach (Button b in buttons)
        {
            row.Children.Add(b);
        }
        _body.Children.Add(row);
    }

    private void Step1()
    {
        Header("Step 1 of 2");
        _body.Children.Add(_kit.Body("Switch the TV to the PC, so it shows this computer. Then press Next."));
        Buttons(_kit.SmallButton("Cancel", Close), _kit.SmallButton("Next", async () => await CaptureAsync(first: true)));
    }

    private void Step2()
    {
        Header("Step 2 of 2");
        _body.Children.Add(_kit.Body("Now switch the TV to another input — ideally another HDMI input or the TV tuner, not the home screen. Then press Next."));
        _body.Children.Add(_kit.Muted("(You can come back to the PC afterwards.)"));
        Buttons(_kit.SmallButton("Cancel", Close), _kit.SmallButton("Next", async () => await CaptureAsync(first: false)));
    }

    private async Task CaptureAsync(bool first)
    {
        Header(first ? "Step 1 of 2" : "Step 2 of 2");
        _body.Children.Add(_kit.Body("Asking the TV…"));
        TvSnapshot snap = await AdbTools.SnapshotAsync(_tv, CancellationToken.None);
        if (!snap.Reached)
        {
            Header("Couldn't reach the TV");
            _body.Children.Add(_kit.Body(snap.Problem));
            Buttons(_kit.SmallButton("Close", Close), _kit.SmallButton("Try again", first ? Step1 : Step2));
            return;
        }
        if (first)
        {
            _onPc = snap;
            Step2();
            return;
        }
        LearnedInput r = TvInputLearning.Learn(_onPc!.Front, _onPc.Settings, snap.Front, snap.Settings);
        Header(r.Quality switch { LearnQuality.Exact => "Done", LearnQuality.AnyInput => "Partly done", _ => "Not found" });
        _body.Children.Add(_kit.Body(r.Summary));
        if (r.Quality == LearnQuality.Failed)
        {
            Buttons(_kit.SmallButton("Close", Close), _kit.SmallButton("Try again", Step1));
        }
        else
        {
            Buttons(_kit.SmallButton("Try again", Step1), _kit.SmallButton("Use this", () =>
            {
                _result = r;
                Close();
            }));
        }
    }
}
