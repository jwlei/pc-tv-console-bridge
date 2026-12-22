using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using PcTvConsoleBridge.Core.Settings;

namespace PcTvConsoleBridge.Platform.Processes;

public sealed record ProcessResult(int ExitCode, string Output, bool TimedOut);

/// <summary>
/// Starts programs safely: only full paths to an existing .exe, never through a command shell, every argument passed
/// separately (so nothing in a setting can add a second command), and with a time limit when waiting.
/// </summary>
public static class SafeProcess
{
    private static readonly TimeSpan OutputFlushLimit = TimeSpan.FromSeconds(2);

    /// <summary>Null when <paramref name="exePath"/> is a usable program, else why not.</summary>
    public static string? CheckExe(string? exePath)
    {
        if (!SettingsValidator.IsExePath(exePath))
        {
            return "not a full path to an .exe";
        }
        return File.Exists(exePath) ? null : "file not found";
    }

    /// <summary>Starts a program without waiting. Returns false when it couldn't start.</summary>
    public static bool Start(string exePath, IEnumerable<string>? arguments = null)
    {
        if (CheckExe(exePath) is not null)
        {
            return false;
        }
        var info = Info(exePath, arguments);
        try
        {
            using Process? p = Process.Start(info);
            return p is not null;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Runs a program and waits for it (at most <paramref name="timeout"/>, then it is killed).
    /// Output (stdout + stderr) is captured, capped at 256 KB.</summary>
    public static ProcessResult Run(string exePath, IEnumerable<string> arguments, TimeSpan timeout, CancellationToken cancel = default) =>
        Run(exePath, arguments, timeout, input: null, cancel);

    /// <summary>As above, with <paramref name="input"/> written to the program's standard input (then closed).</summary>
    public static ProcessResult Run(string exePath, IEnumerable<string> arguments, TimeSpan timeout, string? input, CancellationToken cancel = default)
    {
        string? problem = CheckExe(exePath);
        if (problem is not null)
        {
            return new ProcessResult(-1, problem, false);
        }
        ProcessStartInfo info = Info(exePath, arguments);
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        info.StandardOutputEncoding = Encoding.UTF8;
        info.StandardErrorEncoding = Encoding.UTF8;
        info.CreateNoWindow = true;
        info.RedirectStandardInput = input is not null;

        var output = new StringBuilder();
        const int maxChars = 256 * 1024;
        void Append(object? _, DataReceivedEventArgs e)
        {
            if (e.Data is null)
            {
                return;
            }
            lock (output)
            {
                if (output.Length < maxChars)
                {
                    output.AppendLine(e.Data);
                }
            }
        }

        try
        {
            using var p = new Process { StartInfo = info };
            p.OutputDataReceived += Append;
            p.ErrorDataReceived += Append;
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            if (input is not null)
            {
                p.StandardInput.Write(input);
                p.StandardInput.Close();
            }
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            cts.CancelAfter(timeout);
            try
            {
                p.WaitForExitAsync(cts.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                TryKill(p);
                return new ProcessResult(-1, Text(output), true);
            }
            // Let the output readers finish, but not forever: a program that starts a background service (adb starts
            // its server) can hand the output pipe on to it, and the pipe then never closes.
            p.WaitForExit(OutputFlushLimit);
            return new ProcessResult(p.ExitCode, Text(output), false);
        }
        catch (Win32Exception e)
        {
            return new ProcessResult(-1, e.Message, false);
        }
    }

    /// <summary>IDs of the running processes of "foo.exe".</summary>
    public static IReadOnlyList<int> ProcessIdsOf(string exeName)
    {
        ArgumentException.ThrowIfNullOrEmpty(exeName);
        string name = exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exeName[..^4] : exeName;
        Process[] all = Process.GetProcessesByName(name);
        try
        {
            return [.. all.Select(p => p.Id)];
        }
        finally
        {
            foreach (Process p in all)
            {
                p.Dispose();
            }
        }
    }

    public static bool IsRunning(string exeName) => ProcessIdsOf(exeName).Count > 0;

    /// <summary>When the earliest running process of "foo.exe" started (local time); null when none runs or none can
    /// be read (an elevated process denies it).</summary>
    public static DateTime? StartedAt(string exeName)
    {
        ArgumentException.ThrowIfNullOrEmpty(exeName);
        string name = exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exeName[..^4] : exeName;
        Process[] all = Process.GetProcessesByName(name);
        try
        {
            DateTime? earliest = null;
            foreach (Process p in all)
            {
                try
                {
                    DateTime started = p.StartTime;
                    earliest = earliest is DateTime e && e <= started ? e : started;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    // exited meanwhile, or no access
                }
            }
            return earliest;
        }
        finally
        {
            foreach (Process p in all)
            {
                p.Dispose();
            }
        }
    }

    /// <summary>The program file names ("game.exe") of every running process, in one pass (cheaper than asking per program).</summary>
    public static IReadOnlySet<string> RunningExeNames() => RunningProcesses().Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every running program ("game.exe", any case) with its process IDs, in one pass.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<int>> RunningProcesses()
    {
        Process[] all = Process.GetProcesses();
        try
        {
            return all.GroupBy(p => p.ProcessName + ".exe", StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<int>)[.. g.Select(p => p.Id)], StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            foreach (Process p in all)
            {
                p.Dispose();
            }
        }
    }

    private static ProcessStartInfo Info(string exePath, IEnumerable<string>? arguments)
    {
        var info = new ProcessStartInfo(exePath)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exePath)!,
        };
        foreach (string a in arguments ?? [])
        {
            info.ArgumentList.Add(a);
        }
        return info;
    }

    private static string Text(StringBuilder sb)
    {
        lock (sb)
        {
            return sb.ToString();
        }
    }

    private static void TryKill(Process p)
    {
        try
        {
            p.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
        }
        catch (Win32Exception)
        {
        }
    }
}
