using ModelContextProtocol;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp;

/// <summary>
/// Extra path rules on top of <see cref="FolderPathResolver"/> (which only keeps paths inside the focused project):
/// plain Markdown documents only, no attachments folder and no symbolic links anywhere on the path.
/// </summary>
public static class McpPathGuard
{
    public const string AttachmentsFolder = "_attachments";

    private const string NotAllowed =
        "Path is not allowed. Only Markdown documents inside the focused project are available.";

    /// <summary>Checks the path of a document (relative to the project folder) and returns it with '/' separators.</summary>
    /// <exception cref="McpException">The path is not one the server may read.</exception>
    public static string NormalizeDocumentPath(string? path)
    {
        var normalized = NormalizeSegments(path, allowEmpty: false);
        if (!normalized.EndsWith(DocumentFileName.Extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException(NotAllowed);
        }
        return normalized;
    }

    /// <summary>Checks a folder path (relative to the project folder); empty means the top level.</summary>
    /// <exception cref="McpException">The path is not one the server may read.</exception>
    public static string NormalizeFolderPath(string? path) => NormalizeSegments(path, allowEmpty: true);

    /// <summary>True if the path (relative to the documents folder) passes the plain path rules, without throwing.</summary>
    public static bool IsAllowedRelativePath(string relativePath)
    {
        try
        {
            NormalizeSegments(relativePath, allowEmpty: true);
            return true;
        }
        catch (McpException)
        {
            return false;
        }
    }

    /// <summary>Whether any folder or file on the way from <paramref name="documentsRoot"/> to the path is a symbolic link or junction.</summary>
    public static bool HasReparsePoint(string documentsRoot, string relativePath)
    {
        var current = Path.GetFullPath(documentsRoot);
        foreach (var segment in relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            try
            {
                if (File.Exists(current) || Directory.Exists(current))
                {
                    if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return true; // cannot tell, so do not serve it
            }
        }
        return false;
    }

    private static string NormalizeSegments(string? path, bool allowEmpty)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return allowEmpty ? string.Empty : throw new McpException(NotAllowed);
        }

        // Absolute paths, drive letters, UNC paths and alternate data streams.
        if (path.StartsWith('/') || path.StartsWith('\\') || path.Contains(':') || Path.IsPathRooted(path))
        {
            throw new McpException(NotAllowed);
        }

        var invalid = Path.GetInvalidFileNameChars();
        var segments = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            if (HiddenPaths.IsHiddenName(segment) // also "." and ".."; hidden folders (history, recycle bin) are not content
                || segment.EndsWith(' ') || segment.EndsWith('.') // Windows silently drops these, which would hide the real name
                || segment.IndexOfAny(invalid) >= 0
                || segment.Equals(AttachmentsFolder, StringComparison.OrdinalIgnoreCase))
            {
                throw new McpException(NotAllowed);
            }
        }

        var normalized = string.Join('/', segments);
        if (normalized.Length == 0 && !allowEmpty)
        {
            throw new McpException(NotAllowed);
        }
        return normalized;
    }
}
