using System.Runtime.InteropServices;
using System.Windows.Interop;
using PcTvConsoleBridge.Core.Input;

namespace PcTvConsoleBridge.App.Ui;

/// <summary>Global hotkeys (RegisterHotKey) on a hidden message window. A hotkey another program already uses can't
/// be registered: <see cref="Register"/> returns false and the caller says so.</summary>
internal sealed partial class Hotkeys : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;
    private readonly HwndSource _window;
    private readonly Dictionary<int, Action> _actions = [];
    private int _nextId = 1;

    public Hotkeys()
    {
        _window = new HwndSource(new HwndSourceParameters("PcTvConsoleBridge.Hotkeys") { ParentWindow = new nint(-3) });   // message-only
        _window.AddHook(WndProc);
    }

    public bool Register(Hotkey hotkey, Action action)
    {
        ArgumentNullException.ThrowIfNull(hotkey);
        int id = _nextId++;
        // Win32 modifier bits: Alt 1, Ctrl 2, Shift 4, Win 8 — the same as HotkeyModifiers.
        if (!RegisterHotKey(_window.Handle, id, (uint)hotkey.Modifiers | MOD_NOREPEAT, (uint)hotkey.VirtualKey))
        {
            return false;
        }
        _actions[id] = action;
        return true;
    }

    public void UnregisterAll()
    {
        foreach (int id in _actions.Keys)
        {
            UnregisterHotKey(_window.Handle, id);
        }
        _actions.Clear();
    }

    public void Dispose()
    {
        UnregisterAll();
        _window.RemoveHook(WndProc);
        _window.Dispose();
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _actions.TryGetValue((int)wParam, out Action? action))
        {
            handled = true;
            action();
        }
        return 0;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint vk);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hwnd, int id);
}
