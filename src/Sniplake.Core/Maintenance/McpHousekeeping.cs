using Sniplake.Core.Settings;

namespace Sniplake.Core.Maintenance;

/// <summary>What is in the MCP leftovers next to settings.json.</summary>
/// <param name="BackupFiles">Copies in <c>mcp-backups</c> older than the asked days.</param>
/// <param name="BackupBytes">Their size.</param>
/// <param name="LogBytes">Size of <c>mcp-requests.log</c> (and its rotated copy).</param>
public sealed record McpLeftovers(IReadOnlyList<string> BackupFiles, long BackupBytes, long LogBytes);

/// <summary>
/// Tidies what the MCP server leaves next to settings.json: copies of items made before their text was replaced
/// (<c>mcp-backups</c>) and the request log. Workspace-wide, so it belongs to the dialog opened from settings. Only file
/// names and sizes are looked at, never any text.
/// </summary>
public static class McpHousekeeping
{
    public const string BackupFolderName = "mcp-backups";
    public const int DefaultBackupDays = 30;

    /// <summary>Finds the leftovers; backup copies must be at least <paramref name="backupDays"/> days old.</summary>
    public static McpLeftovers Find(string settingsPath, int backupDays, DateTime now)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(settingsPath))!;
        var files = new List<string>();
        long backupBytes = 0;
        var backups = Path.Combine(directory, BackupFolderName);
        if (Directory.Exists(backups))
        {
            var limit = now.AddDays(-Math.Max(0, backupDays));
            foreach (var file in Directory.EnumerateFiles(backups, "*", SearchOption.AllDirectories))
            {
                var info = new FileInfo(file);
                if (info.LastWriteTime <= limit)
                {
                    files.Add(file);
                    backupBytes += info.Length;
                }
            }
        }

        var log = McpRequestLog.PathFor(settingsPath);
        long logBytes = 0;
        foreach (var path in new[] { log, log + ".1" })
        {
            if (File.Exists(path))
            {
                logBytes += new FileInfo(path).Length;
            }
        }

        return new McpLeftovers(files, backupBytes, logBytes);
    }

    /// <summary>Deletes the found backup copies (and folders left empty); returns how many files went.</summary>
    public static int DeleteBackups(string settingsPath, IReadOnlyList<string> files)
    {
        var backups = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!, BackupFolderName));
        var deleted = 0;
        foreach (var file in files)
        {
            var full = Path.GetFullPath(file);
            if (!full.StartsWith(backups + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                continue; // only inside the backup folder
            }

            try
            {
                File.Delete(full);
                deleted++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // left; the next run offers it again
            }
        }

        if (Directory.Exists(backups))
        {
            foreach (var folder in Directory.EnumerateDirectories(backups, "*", SearchOption.AllDirectories).OrderByDescending(f => f.Length))
            {
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(folder).Any())
                    {
                        Directory.Delete(folder);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // an empty folder is harmless
                }
            }
        }

        return deleted;
    }

    /// <summary>Clears the request log.</summary>
    public static void ClearLog(string settingsPath) => McpRequestLog.Clear(McpRequestLog.PathFor(settingsPath));
}
