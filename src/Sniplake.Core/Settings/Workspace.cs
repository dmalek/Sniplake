namespace Sniplake.Core.Settings;

/// <summary>A named root folder; each workspace has its own projects, actions and templates.</summary>
public sealed class Workspace
{
    public Workspace()
    {
    }

    public Workspace(string name, string path)
    {
        Id = NewId();
        Name = name;
        Path = path;

        // Defaults of a new workspace. The parameterless constructor (used when settings are loaded) leaves these off,
        // so a workspace stored without the values never gains access to the MCP server.
        McpEnabled = true;
        McpAllowCreate = true;
        McpAllowEdit = true;
    }

    /// <summary>
    /// Identifies the workspace for good: it stays the same when the workspace is renamed. Settings written before
    /// workspaces had ids get one in <see cref="WorkspaceCatalog.Normalize"/>.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    /// <summary>Whether the local MCP server (<c>sniplake-mcp.exe</c>) may use this workspace. On for a new workspace, off when the stored one has no value.</summary>
    public bool McpEnabled { get; set; }

    /// <summary>Whether the MCP server may create documents in this workspace (needs the MCP tag). On for a new workspace, off when the stored one has no value.</summary>
    public bool McpAllowCreate { get; set; }

    /// <summary>Whether the MCP server may change documents of this workspace that carry the MCP tag (needs the tag). On for a new workspace, off when the stored one has no value.</summary>
    public bool McpAllowEdit { get; set; }

    /// <summary>
    /// Whether the MCP server may import files from the computer into this workspace (needs the MCP tag). Off for a new workspace too:
    /// it reads files outside the workspace, so the user switches it on on purpose.
    /// </summary>
    public bool McpAllowImport { get; set; }

    /// <summary>Whether every new document the user creates gets the MCP tag at once, so the assistant may edit it. Needs editing on. Off by default.</summary>
    public bool McpTagNewDocuments { get; set; }

    /// <summary>
    /// Name of the project (a top-level folder of <c>projects/</c>) the MCP server is locked to; empty = not locked, the
    /// assistant chooses the project itself. Only the user sets it (right-click on a project in Sniplake).
    /// </summary>
    public string McpFocusedProject { get; set; } = string.Empty;

    /// <summary>
    /// Narrows the locked project focus to one folder (with its subfolders), one document or one topic of the project; what it is
    /// says <see cref="McpFocusedScopeKind"/>. For a folder or a document it is a path relative to the project folder, using /;
    /// for a topic it is the topic name. Empty = the whole project. Only meaningful while <see cref="McpFocusedProject"/> is set;
    /// only the user sets it (right-click in Sniplake).
    /// </summary>
    public string McpFocusedScope { get; set; } = string.Empty;

    /// <summary>What <see cref="McpFocusedScope"/> is: <c>folder</c>, <c>document</c> or <c>topic</c> (see <see cref="FocusKinds"/>). Empty (or unknown) means no narrowing.</summary>
    public string McpFocusedScopeKind { get; set; } = string.Empty;

    public static string NewId() => Guid.NewGuid().ToString("N");
}
