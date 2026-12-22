using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using PcTvConsoleBridge.Core.Input;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>Builds a part of a window again without losing the place of whoever uses the keyboard, the controller or a
/// screen reader (<see cref="FocusMemory"/>).</summary>
internal static class FocusKeeper
{
    public static void Around(FrameworkElement root, Action rebuild)
    {
        List<FrameworkElement> before = Keyboard.FocusedElement is FrameworkElement ? Stops(root) : [];
        int focused = before.FindIndex(e => e.IsKeyboardFocusWithin);
        string[] ids = [.. before.Select(Id)];
        rebuild();
        if (focused < 0)
        {
            return;   // the focus is elsewhere: leave it there
        }
        root.UpdateLayout();   // new controls can take the focus only once they are really in the window
        List<FrameworkElement> after = Stops(root);
        int next = FocusMemory.Successor(ids, focused, [.. after.Select(Id)]);
        if (next >= 0)
        {
            after[next].Focus();
        }
    }

    /// <summary>The controls Tab stops at, in the order they were added.</summary>
    private static List<FrameworkElement> Stops(DependencyObject root)
    {
        var stops = new List<FrameworkElement>();
        foreach (DependencyObject child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is FrameworkElement { Focusable: true } e && KeyboardNavigation.GetIsTabStop(e))
            {
                if (e.IsEnabled && e.Visibility == Visibility.Visible)
                {
                    stops.Add(e);   // what is inside it (a button's text, a list's items) belongs to it
                }
            }
            else
            {
                stops.AddRange(Stops(child));
            }
        }
        return stops;
    }

    private static string Id(FrameworkElement e) =>
        AutomationProperties.GetAutomationId(e) is { Length: > 0 } id ? id : AutomationProperties.GetName(e);
}
