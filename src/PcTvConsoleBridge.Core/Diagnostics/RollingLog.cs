using System.Globalization;
using System.Text;

namespace PcTvConsoleBridge.Core.Diagnostics;

/// <summary>
/// Small log of decisions (never typed input). One file plus one older file: when the file passes
/// <see cref="MaxBytes"/> it becomes "*.1.log" and a new one starts. Thread-safe; never throws.
/// </summary>
public sealed class RollingLog
{
    private readonly Lock _lock = new();
    private readonly Func<DateTime> _clock;

    public RollingLog(string path, long maxBytes = 512 * 1024, Func<DateTime>? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1024);
        FilePath = Path.GetFullPath(path);
        MaxBytes = maxBytes;
        _clock = clock ?? (() => DateTime.Now);
    }

    public string FilePath { get; }
    public long MaxBytes { get; }
    public string OlderFilePath => Path.ChangeExtension(FilePath, ".1" + Path.GetExtension(FilePath));

    /// <summary>Raised after each line is written (the Diagnostics screen shows it live).</summary>
    public event EventHandler<string>? LineWritten;

    public void Write(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        // One line per entry: no line breaks can be smuggled in from window titles etc.
        string line = _clock().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " +
                      message.Replace('\r', ' ').Replace('\n', ' ');
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length >= MaxBytes)
                {
                    File.Move(FilePath, OlderFilePath, overwrite: true);
                }
                File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Logging must never take the app down.
        }
        LineWritten?.Invoke(this, line);
    }
}
