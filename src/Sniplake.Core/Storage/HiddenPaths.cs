namespace Sniplake.Core.Storage;

/// <summary>
/// The rule for hidden folders: a folder or file whose name starts with "." (for example a project's
/// <c>.history</c> and <c>.recycle-bin</c>) belongs to the application, not to the user's content. It is never indexed,
/// listed, shared or reachable through the MCP server.
/// </summary>
public static class HiddenPaths
{
    public const char Prefix = '.';

    /// <summary>Whether a single folder or file name is hidden.</summary>
    public static bool IsHiddenName(string? name) => !string.IsNullOrEmpty(name) && name[0] == Prefix;

    /// <summary>Whether any segment of a path relative to the root (either separator) is hidden.</summary>
    public static bool IsHidden(string? relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
        {
            return false;
        }

        foreach (var segment in relativePath.Split('/', '\\'))
        {
            if (IsHiddenName(segment))
            {
                return true;
            }
        }
        return false;
    }
}
