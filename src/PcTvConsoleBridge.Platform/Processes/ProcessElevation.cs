using System.Runtime.InteropServices;
using PcTvConsoleBridge.Platform.Native;

namespace PcTvConsoleBridge.Platform.Processes;

/// <summary>
/// Whether a program runs as administrator. The app runs as a normal user, and Windows doesn't let a normal program
/// move, resize or message the windows of an administrator's program (UIPI), so those windows can't follow the TV.
/// </summary>
public static unsafe partial class ProcessElevation
{
    private const uint TOKEN_QUERY = 0x0008;
    private const int TokenElevation = 20;

    /// <summary>True when the process runs as administrator; also true when Windows won't even let the app look at
    /// it (which is what happens with an administrator's program); false when it's a normal program; null when it is
    /// gone or can't be asked.</summary>
    public static bool? IsElevated(int processId)
    {
        nint process = Kernel32.OpenProcess(Kernel32.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);
        if (process == 0)
        {
            return Marshal.GetLastPInvokeError() == 5 ? true : null;   // ERROR_ACCESS_DENIED
        }
        try
        {
            if (!OpenProcessToken(process, TOKEN_QUERY, out nint token))
            {
                return Marshal.GetLastPInvokeError() == 5 ? true : null;
            }
            try
            {
                uint elevated = 0, size = 0;
                return GetTokenInformation(token, TokenElevation, &elevated, sizeof(uint), &size) ? elevated != 0 : null;
            }
            finally
            {
                Kernel32.CloseHandle(token);
            }
        }
        finally
        {
            Kernel32.CloseHandle(process);
        }
    }

    /// <summary>The app itself runs as administrator (then it can move every window).</summary>
    public static bool ThisIsElevated { get; } = IsElevated(Environment.ProcessId) == true;

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out nint token);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(nint token, int informationClass, void* information, uint length, uint* returned);
}
