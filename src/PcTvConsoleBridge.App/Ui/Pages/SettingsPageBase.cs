using System.Windows.Controls;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App.Ui.Pages;

/// <summary>
/// A settings page: builds itself from the shared draft. Choices and switches rebuild the page (things may appear or
/// disappear) and the focus goes to the same control again; typing in a field only updates the draft, so the cursor
/// stays where it is.
/// </summary>
internal abstract class SettingsPageBase : UserControl
{
    protected SettingsPageBase(SettingsDraft draft)
    {
        Draft = draft;
        Kit = new UiKit(this);
        Content = Root;
        Loaded += (_, _) => EnsureBuilt();
    }

    protected SettingsDraft Draft { get; }
    protected UiKit Kit { get; }
    protected StackPanel Root { get; } = new();
    protected AppSettings S => Draft.Current;

    /// <summary>A choice or switch changed: update and redraw.</summary>
    protected void Set(Func<AppSettings, AppSettings> change)
    {
        Draft.Update(change);
        Rebuild();
    }

    /// <summary>A field changed: update only.</summary>
    protected void Type(Func<AppSettings, AppSettings> change) => Draft.Update(change);

    /// <summary>Builds the page if it hasn't been yet (also before it is shown, e.g. for offscreen pictures).</summary>
    public void EnsureBuilt()
    {
        if (Root.Children.Count == 0)
        {
            Rebuild();
        }
    }

    protected void Rebuild() => FocusKeeper.Around(Root, () =>
    {
        Root.Children.Clear();
        Build();
    });

    protected abstract void Build();

    protected static int ParseInt(string text, int invalid) =>
        int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int v) ? v : invalid;
}
