using System.Text.Json;

namespace Sniplake.Core.Import;

/// <summary>One import of one file. The only place the source path is kept (never on the imported item); never carries the text.</summary>
/// <param name="Source">Where the text came from (the full path of the file).</param>
/// <param name="Item">Relative path of the new item; empty when the file was not imported.</param>
/// <param name="Error">Why it was not imported; empty on success.</param>
public sealed record ImportLogEntry(
    DateTimeOffset Time,
    ImportInitiator Initiator,
    string Workspace,
    string Source,
    long Bytes,
    string Item,
    string Error);

public interface IImportLog
{
    void Write(ImportLogEntry entry);
}

/// <summary>
/// The import log, one JSON object per line in <c>import.log</c> next to settings.json (never in the root folder). The application
/// shows it; both the application and the MCP server append to it. A record that cannot be written never fails an import.
/// </summary>
public sealed class FileImportLog : IImportLog
{
    public const string FileName = "import.log";
    private const long MaxBytes = 1_000_000;
    private static readonly object Lock = new();

    private readonly string _path;

    public FileImportLog(string path)
    {
        _path = path;
    }

    public static string PathFor(string settingsPath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!, FileName);

    public void Write(ImportLogEntry entry)
    {
        var line = JsonSerializer.Serialize(entry);
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                if (File.Exists(_path) && new FileInfo(_path).Length > MaxBytes)
                {
                    File.Move(_path, _path + ".1", overwrite: true);
                }
                using var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var writer = new StreamWriter(stream);
                writer.WriteLine(line);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The import is done either way.
        }
    }

    /// <summary>The newest records first (at most <paramref name="max"/>), optionally of one initiator.</summary>
    public static IReadOnlyList<ImportLogEntry> Read(string path, ImportInitiator? initiator = null, int max = 500)
    {
        var entries = new List<ImportLogEntry>();
        try
        {
            if (!File.Exists(path))
            {
                return entries;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                try
                {
                    if (JsonSerializer.Deserialize<ImportLogEntry>(line) is { } entry && (initiator is null || entry.Initiator == initiator))
                    {
                        entries.Add(entry);
                    }
                }
                catch (JsonException)
                {
                    // A damaged line is skipped.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Show what was read so far.
        }

        entries.Reverse();
        return entries.Count > max ? entries.GetRange(0, max) : entries;
    }

    public static void Clear(string path)
    {
        try
        {
            lock (Lock)
            {
                File.Delete(path);
                File.Delete(path + ".1");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left as it is; the window shows it again.
        }
    }
}
