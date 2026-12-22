using System.ComponentModel;
using System.Diagnostics;
using PcTvConsoleBridge.Core.Diagnostics;

namespace PcTvConsoleBridge.Platform.Processes;

/// <summary>This app's own processes in this Windows session, whatever its program file is called.</summary>
public static class AppCopies
{
    /// <summary>The copy this code runs in; null when its version can't be read.</summary>
    public static AppCopy? Own() => Read(Environment.ProcessPath);

    /// <summary>Another running copy; null when there is none or Windows doesn't say which file it is.</summary>
    public static AppCopy? Other()
    {
        AppCopy? found = null;
        ForEachOther(p => found ??= Read(p.MainModule?.FileName));
        return found;
    }

    /// <summary>Waits until every other copy has ended, so its file can be replaced.</summary>
    public static void WaitUntilClosed(TimeSpan limit) => ForEachOther(p => p.WaitForExit(limit));

    private static void ForEachOther(Action<Process> action)
    {
        using var own = Process.GetCurrentProcess();
        foreach (Process p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id != own.Id && SecondStart.IsThisApp(p.ProcessName) && p.SessionId == own.SessionId)
                    {
                        action(p);
                    }
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException)
                {
                    // It ended meanwhile, or Windows doesn't allow a look.
                }
            }
        }
    }

    private static AppCopy? Read(string? exePath) =>
        exePath is not null && File.Exists(exePath) && Version.TryParse(FileVersionInfo.GetVersionInfo(exePath).FileVersion, out Version? v)
            ? new AppCopy(exePath, v)
            : null;
}
