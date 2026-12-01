using System.Text.Json;
using System.Text.Json.Serialization;

namespace PcTvConsoleBridge.Core.Settings;

/// <summary>Result of loading a JSON file.</summary>
public enum LoadOutcome
{
    /// <summary>Read fine.</summary>
    Loaded,

    /// <summary>No file yet: defaults.</summary>
    Missing,

    /// <summary>The file was broken: it was kept as *.bad-&lt;time&gt; and defaults are used.</summary>
    Corrupt,
}

/// <summary>
/// Reads and writes one JSON file safely: writes go to a temporary file that then replaces the old one, so a crash
/// or power cut never leaves half a file; a broken file is set aside (never silently overwritten) and defaults used.
/// </summary>
public sealed class JsonFileStore<T> where T : class, new()
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
        MaxDepth = 16,
    };

    private const long MaxFileBytes = 4 * 1024 * 1024;
    private readonly Lock _lock = new();

    public JsonFileStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Path = System.IO.Path.GetFullPath(path);
    }

    public string Path { get; }

    public (T Value, LoadOutcome Outcome) Load()
    {
        lock (_lock)
        {
            if (!File.Exists(Path))
            {
                return (new T(), LoadOutcome.Missing);
            }
            try
            {
                var info = new FileInfo(Path);
                if (info.Length > MaxFileBytes)
                {
                    throw new InvalidDataException("file too large");
                }
                T? value = JsonSerializer.Deserialize<T>(File.ReadAllText(Path), Options);
                return value is null ? SetAside() : (value, LoadOutcome.Loaded);
            }
            catch (Exception e) when (e is JsonException or InvalidDataException or NotSupportedException)
            {
                return SetAside();
            }
        }
    }

    public void Save(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        lock (_lock)
        {
            string dir = System.IO.Path.GetDirectoryName(Path)!;
            Directory.CreateDirectory(dir);
            string temp = Path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
            File.Move(temp, Path, overwrite: true);
        }
    }

    private (T, LoadOutcome) SetAside()
    {
        string bad = $"{Path}.bad-{DateTime.Now:yyyyMMdd-HHmmss}";
        try
        {
            File.Move(Path, bad, overwrite: true);
        }
        catch (IOException)
        {
            // Can't move it (locked): still use defaults, the next save replaces it.
        }
        return (new T(), LoadOutcome.Corrupt);
    }
}
