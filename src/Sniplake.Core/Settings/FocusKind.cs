namespace Sniplake.Core.Settings;

/// <summary>What the narrowed MCP focus points at; it says how <see cref="Workspace.McpFocusedScope"/> is read.</summary>
public enum FocusKind
{
    /// <summary>A folder of the project with its subfolders; the scope is its path inside the project.</summary>
    Folder,

    /// <summary>One document of the project; the scope is its path inside the project (ends with .md).</summary>
    Document,
}

/// <summary>The names of <see cref="FocusKind"/> as they are stored in the settings and told to the assistant.</summary>
public static class FocusKinds
{
    public static string Key(FocusKind kind) => kind switch
    {
        FocusKind.Document => "document",
        _ => "folder",
    };

    /// <summary>Reads a stored name; false for an empty or unknown one (a narrowing without a kind is not used; a stored "topic" (an older version) is not used either, so the focus is the whole project).</summary>
    public static bool TryParse(string? key, out FocusKind kind)
    {
        switch (key)
        {
            case "folder":
                kind = FocusKind.Folder;
                return true;
            case "document":
                kind = FocusKind.Document;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}
