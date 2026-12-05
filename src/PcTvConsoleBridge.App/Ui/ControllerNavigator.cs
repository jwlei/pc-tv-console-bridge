using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using PcTvConsoleBridge.Core.Input;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// Lets the app's own windows (Settings, setup, tray menu, questions) be used from the couch: while one of them is the
/// active window, the D-pad or left stick moves the focus, A / ✕ presses, B / ○ closes the window. Nothing happens
/// while another program is in front, or while a game runs.
/// </summary>
internal sealed class ControllerNavigator : IDisposable
{
    private readonly DispatcherTimer _timer;
    private readonly Func<NavButtons> _read;
    private readonly Func<bool> _allowed;
    private readonly NavRepeater _repeater = new();

    /// <param name="allowed">Asked on each press: false while a game runs (its player's controller must not move
    /// around a Settings window someone uses at the desk).</param>
    public ControllerNavigator(Func<NavButtons> read, Func<bool> allowed)
    {
        _read = read;
        _allowed = allowed;
        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    private void Tick()
    {
        // Windows can hand focus to a notification or the loading screen; B / ○ there must not close them.
        Window? active = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w is not IDisplayOnlyWindow);
        TimeSpan now = TimeSpan.FromMilliseconds(Environment.TickCount64);
        if (active is null)
        {
            _repeater.Update(NavButtons.None, now);
            return;
        }
        NavButtons pressed = _repeater.Update(_read(), now);
        if (pressed == NavButtons.None || !_allowed())
        {
            return;
        }
        if (pressed.HasFlag(NavButtons.Back))
        {
            active.Close();
            return;
        }
        if (pressed.HasFlag(NavButtons.Confirm))
        {
            Press(Keyboard.FocusedElement);
            return;
        }
        UIElement? focused = Keyboard.FocusedElement as UIElement;
        if (focused is null || Window.GetWindow(focused) != active)
        {
            active.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
            return;
        }
        (FocusNavigationDirection direction, FocusNavigationDirection fallback) = pressed switch
        {
            _ when pressed.HasFlag(NavButtons.Up) => (FocusNavigationDirection.Up, FocusNavigationDirection.Previous),
            _ when pressed.HasFlag(NavButtons.Down) => (FocusNavigationDirection.Down, FocusNavigationDirection.Next),
            _ when pressed.HasFlag(NavButtons.Left) => (FocusNavigationDirection.Left, FocusNavigationDirection.Previous),
            _ => (FocusNavigationDirection.Right, FocusNavigationDirection.Next),
        };
        if (!focused.MoveFocus(new TraversalRequest(direction)))
        {
            focused.MoveFocus(new TraversalRequest(fallback));
        }
        (Keyboard.FocusedElement as FrameworkElement)?.BringIntoView();
    }

    /// <summary>A / ✕: presses the focused button, like Enter.</summary>
    private static void Press(IInputElement? focused)
    {
        if (focused is ButtonBase button && button.IsEnabled)
        {
            if (UIElementAutomationPeer.CreatePeerForElement(button)?.GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke)
            {
                invoke.Invoke();
            }
            else
            {
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
        }
        else if (focused is ComboBoxItem item)
        {
            item.IsSelected = true;
            if (ItemsControl.ItemsControlFromItemContainer(item) is ComboBox owner)
            {
                owner.IsDropDownOpen = false;
            }
        }
        else if (focused is ComboBox dropdown)
        {
            dropdown.IsDropDownOpen = !dropdown.IsDropDownOpen;
        }
        else if (focused is TextBox box)
        {
            box.SelectAll();
        }
    }

    public void Dispose() => _timer.Stop();
}
