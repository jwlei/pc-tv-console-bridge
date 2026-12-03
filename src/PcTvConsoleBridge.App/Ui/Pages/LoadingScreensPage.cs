using System.Windows.Controls;
using PcTvConsoleBridge.Core.Launchers;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>Settings → Appearance, below the theme: the loading screens shown on the TV while the console home starts
/// and when a game quits (on/off, their words, a live preview).</summary>
internal sealed class LoadingScreensPage(SettingsDraft draft) : SettingsPageBase(draft)
{
    /// <summary>The Appearance page: theme on top, loading screens below.</summary>
    public static StackPanel WithAppearance(System.Windows.UIElement appearance, LoadingScreensPage loading)
    {
        ArgumentNullException.ThrowIfNull(loading);
        loading.EnsureBuilt();
        var both = new StackPanel();
        both.Children.Add(appearance);
        both.Children.Add(loading);
        return both;
    }

    protected override void Build()
    {
        LauncherSettings l = S.Launcher;
        if (l.Kind == LauncherKind.None)
        {
            Root.Children.Add(Kit.Card("Loading screens",
                "Shown on the TV while the console home starts. Set up a console home first (Settings → Console home)."));
            return;
        }
        string home = ConsoleHomeNames.Of(l) ?? "your console home";
        var options = new StackPanel();
        AddScreen(options, starting: true, $"While {home} starts", l.LoadingScreenOnStart, l.StartTitle, l.StartText,
            on => x => x with { Launcher = x.Launcher with { LoadingScreenOnStart = on } },
            v => x => x with { Launcher = x.Launcher with { StartTitle = v } },
            v => x => x with { Launcher = x.Launcher with { StartText = v } });
        AddScreen(options, starting: false, $"When a game quits and {home} comes back", l.LoadingScreenOnReturn, l.ReturnTitle, l.ReturnText,
            on => x => x with { Launcher = x.Launcher with { LoadingScreenOnReturn = on } },
            v => x => x with { Launcher = x.Launcher with { ReturnTitle = v } },
            v => x => x with { Launcher = x.Launcher with { ReturnText = v } });
        Root.Children.Add(Kit.Card("Loading screens",
            "A calm full-screen picture on the TV instead of the desktop, faded out once the console home is ready. " +
            "Empty fields use the text shown under them; {home} becomes the console home's name.", options));
    }

    private void AddScreen(StackPanel to, bool starting, string label, bool on, string title, string text,
        Func<bool, Func<AppSettings, AppSettings>> setOn, Func<string, Func<AppSettings, AppSettings>> setTitle,
        Func<string, Func<AppSettings, AppSettings>> setText)
    {
        Button sw = Kit.Switch(label, null, on, v => Set(setOn(v)));
        to.Children.Add(sw);
        if (!on)
        {
            return;
        }
        var previewTitle = new TextBlock
        {
            FontFamily = (System.Windows.Media.FontFamily)FindResource("HeadingFont"), FontWeight = System.Windows.FontWeights.SemiBold,
            FontSize = 20, Foreground = Kit.Brush("SweepBaseBrush"), HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        };
        var previewText = new TextBlock
        {
            Style = (System.Windows.Style)FindResource("Muted"), FontSize = 11, HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        };
        void Refresh()
        {
            (string t, string x) = LoadingScreenText.For(S.Launcher, starting, ConsoleHomeNames.Of(S.Launcher) ?? "your console home");
            previewTitle.Text = Text.Spaced(t);
            previewText.Text = x;
        }
        Refresh();
        to.Children.Add(Kit.Row("Title",
            Kit.Field(title, v => { Type(setTitle(v)); Refresh(); }, "Loading screen title", 260),
            $"Empty = \u201c{LoadingScreenText.DefaultTitle}\u201d"));
        to.Children.Add(Kit.Row("Text below",
            Kit.Field(text, v => { Type(setText(v)); Refresh(); }, "Loading screen text", 260),
            $"Empty = \u201c{(starting ? LoadingScreenText.DefaultStartText : LoadingScreenText.DefaultReturnText)}\u201d"));
        var stack = new StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };
        stack.Children.Add(previewTitle);
        stack.Children.Add(new Border
        {
            Width = 120, Height = 2, CornerRadius = new System.Windows.CornerRadius(1), Background = Kit.Brush("AccentBrush"),
            Margin = new System.Windows.Thickness(0, 10, 0, 6),
        });
        stack.Children.Add(previewText);
        to.Children.Add(new Border
        {
            Child = stack, Height = 120, Width = 360, HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Margin = new System.Windows.Thickness(150, 8, 0, 4), CornerRadius = new System.Windows.CornerRadius(6),
            Background = Kit.Brush("BackgroundBrush"), BorderBrush = Kit.Brush("CardBorderBrush"), BorderThickness = new System.Windows.Thickness(1),
        });
    }
}
