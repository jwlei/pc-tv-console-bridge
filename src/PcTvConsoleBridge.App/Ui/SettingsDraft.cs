using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// The settings being edited, shared by every page of a settings window (so pages never overwrite each other).
/// The window decides when it is saved: the Settings window saves valid changes straight away, the first-run setup
/// when it finishes.
/// </summary>
internal sealed class SettingsDraft(AppSettings start)
{
    public AppSettings Current { get; private set; } = start;

    /// <summary>Raised after every change.</summary>
    public event EventHandler? Changed;

    public void Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        AppSettings next = change(Current);
        if (next == Current)
        {
            return;
        }
        Current = next;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<string> Problems => SettingsValidator.Validate(Current);

    /// <summary>Problems for one page: messages start with the page's prefix ("TV:", "Sound:"…).</summary>
    public IReadOnlyList<string> ProblemsFor(params string[] prefixes) =>
        [.. Problems.Where(p => prefixes.Any(x => p.StartsWith(x, StringComparison.Ordinal)))];
}
