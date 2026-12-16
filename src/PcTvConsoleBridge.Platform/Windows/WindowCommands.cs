using System.Runtime.InteropServices;

namespace PcTvConsoleBridge.Platform.Windows;

/// <summary>Asking windows to close, bringing one to the front, and the keyboard state.</summary>
public static unsafe partial class WindowCommands
{
    private const uint WM_CLOSE = 0x10;
    private const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 2;
    private const ushort VK_MENU = 0x12, VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_LBUTTON = 0x01, VK_F5 = 0x74;

    /// <summary>Politely asks the window to close (like clicking ✕).</summary>
    public static void Close(nint hwnd) => PostMessageW(hwnd, WM_CLOSE, 0, 0);

    /// <summary>
    /// Brings a window to the front. Windows only lets the program that has the user's attention do this; when it
    /// refuses, an Alt <b>release</b> lifts the lock, then it is tried once more. Alt is never pressed: a press reaches
    /// the program in front (a game opens its menu bar or pauses), and together with a key the user or another program
    /// holds at that moment it becomes a shortcut (Alt+Tab, the Playnite Overlay's Alt+`).
    /// </summary>
    public static bool Activate(nint hwnd)
    {
        if (IsIconic(hwnd))
        {
            ShowWindow(hwnd, 9);   // SW_RESTORE
        }
        if (GetForegroundWindow() == hwnd || SetForegroundWindow(hwnd))
        {
            return true;
        }
        ReleaseKey(VK_MENU);
        return SetForegroundWindow(hwnd);
    }

    public static bool IsModifierDown() => Down(VK_MENU) || Down(VK_SHIFT) || Down(VK_CONTROL);

    public static bool IsLeftMouseDown() => Down(VK_LBUTTON);

    /// <summary>F5 to the active window (reload a browser tab so its sound moves).</summary>
    public static void SendF5() => SendKey(VK_F5);

    private static bool Down(ushort vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private static void SendKey(ushort vk)
    {
        Input* inputs = stackalloc Input[2];
        inputs[0] = new Input { Type = INPUT_KEYBOARD, Key = new KeyInput { Vk = vk } };
        inputs[1] = new Input { Type = INPUT_KEYBOARD, Key = new KeyInput { Vk = vk, Flags = KEYEVENTF_KEYUP } };
        _ = SendInput(2, inputs, sizeof(Input));   // 0 = blocked (e.g. a secure desktop is up): nothing more to do
    }

    /// <summary>Only the release of a key (nothing is pressed).</summary>
    private static void ReleaseKey(ushort vk)
    {
        Input up = new() { Type = INPUT_KEYBOARD, Key = new KeyInput { Vk = vk, Flags = KEYEVENTF_KEYUP } };
        _ = SendInput(1, &up, sizeof(Input));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyInput
    {
        public ushort Vk;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public KeyInput Key;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessageW(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hwnd, int cmd);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int vk);

    [LibraryImport("user32.dll")]
    private static partial uint SendInput(uint count, Input* inputs, int size);
}
