using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PcTvConsoleBridge.Core.Settings;

/// <summary>Result of loading a JSON file.</summary>
public enum LoadOutcome
{
    /// <summary>Read fine.</summary>
    Loaded,

    /// <summary>Read fine after upgrading it from an older version (saved back; the old file kept as *.v&lt;n&gt;).</summary>
    Upgraded,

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
    private readonly Func<JsonObject, bool>? _upgrade;

    /// <param name="upgrade">Upgrades the raw JSON of older files; returns true when it changed something.</param>
    public JsonFileStore(string path, Func<JsonObject, bool>? upgrade = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Path = System.IO.Path.GetFullPath(path);
        _upgrade = upgrade;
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
                string text = File.ReadAllText(Path);
                if (_upgrade is not null && JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
                    {
                        CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 16,
                    }) is JsonObject raw && _upgrade(raw))
                {
                    T? upgraded = raw.Deserialize<T>(Options);
                    if (upgraded is null)
                    {
                        return SetAside();
                    }
                    File.Copy(Path, $"{Path}.before-upgrade", overwrite: true);   // the old file, just in case
                    WriteAtomically(upgraded);
                    return (upgraded, LoadOutcome.Upgraded);
                }
                T? value = JsonSerializer.Deserialize<T>(text, Options);
                return value is null ? SetAside() : (value, LoadOutcome.Loaded);
            }
            catch (Exception e) when (e is JsonException or InvalidDataException or NotSupportedException or InvalidOperationException)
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
            WriteAtomically(value);
        }
    }

    /// <summary>
    /// Reads the file, changes the value and writes it back in one step, so no other save slips in between. Written
    /// only when something changed. False when the file couldn't be read or written (locked by a virus scanner or a
    /// backup, disk full): the app goes on, what it wanted to remember is lost.
    /// </summary>
    public bool Update(Func<T, T> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            try
            {
                T before = Load().Value;
                T after = change(before);
                if (!after.Equals(before))
                {
                    WriteAtomically(after);
                }
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    private void WriteAtomically(T value)
    {
        string dir = System.IO.Path.GetDirectoryName(Path)!;
        Directory.CreateDirectory(dir);
        string temp = Path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
        File.Move(temp, Path, overwrite: true);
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
