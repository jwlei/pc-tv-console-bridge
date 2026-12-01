using System.Runtime.InteropServices;
using PcTvConsoleBridge.Platform.Native;

namespace PcTvConsoleBridge.Platform;

/// <summary>The app is a windowed program; for command-line modes (--selftest) it writes to the terminal it was
/// started from. When the output is piped (e.g. "| Out-String") it already has somewhere to go.</summary>
public static partial class ConsoleOutput
{
    private const int StdOutputHandle = -11;

    public static void AttachToParentIfNeeded()
    {
        nint h = GetStdHandle(StdOutputHandle);
        if (h == 0 || h == -1)
        {
            Kernel32.AttachConsole(Kernel32.ATTACH_PARENT_PROCESS);
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetStdHandle(int which);
}
