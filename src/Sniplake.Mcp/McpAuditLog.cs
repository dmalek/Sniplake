namespace Sniplake.Mcp;

/// <summary>
/// A short record of what the assistant wrote: time, tool, workspace and the document's path, never any document text. It is the
/// server's own file, not the application's log. A write that cannot be recorded does not fail the tool.
/// </summary>
public sealed class McpAuditLog
{
    private const long MaxBytes = 1_000_000;

    private readonly string _path;
    private readonly object _lock = new();

    public McpAuditLog(string path)
    {
        _path = path;
    }

    public void Write(string tool, string workspace, string documentPath)
    {
        // One line per write; a line break in a path or name must not be able to fake a second record.
        var line = $"{DateTimeOffset.Now:yyyy-MM-ddTHH:mm:sszzz}\t{tool}\t{Clean(workspace)}\t{Clean(documentPath)}";

        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                if (File.Exists(_path) && new FileInfo(_path).Length > MaxBytes)
                {
                    File.Move(_path, _path + ".1", overwrite: true);
                }
                File.AppendAllText(_path, line + Environment.NewLine);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing to do: the document is saved either way.
        }
    }

    private static string Clean(string text) =>
        new(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
}
