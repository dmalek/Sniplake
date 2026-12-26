namespace Sniplake.Core.Settings;

/// <summary>What a request did: it only looked at documents, or it changed something (created, updated).</summary>
public enum McpActivityKind
{
    Read,
    Change,
}

/// <summary>An application that called the MCP server: <paramref name="Active"/> when its last request is recent.</summary>
public sealed record McpClientActivity(string Name, DateTimeOffset LastTime, bool Active);

/// <summary>What the MCP server may do in the active workspace, as the side panel shows it.</summary>
/// <param name="Workspace">Name of the active workspace.</param>
/// <param name="Enabled">The server runs for it (the global switch and the workspace switch are both on).</param>
/// <param name="Project">The project the focus is locked to; empty when there is none.</param>
/// <param name="Scope">Folder or document inside the project the focus is narrowed to (relative path), or the topic it is narrowed to; empty when not narrowed.</param>
/// <param name="AllowCreate">The assistant may create documents and folders.</param>
/// <param name="AllowEdit">The assistant may update documents that carry <paramref name="Tag"/>.</param>
/// <param name="Tag">The tag that marks the documents the assistant may change.</param>
public sealed record McpAccessInfo(
    string Workspace, bool Enabled, string Project, string Scope, bool AllowCreate, bool AllowEdit, string Tag,
    FocusKind? ScopeKind = null)
{
    public static McpAccessInfo From(AppSettings settings)
    {
        var active = WorkspaceCatalog.GetActive(settings);
        FocusKind? scopeKind = null;
        if (active is not null && !string.IsNullOrEmpty(active.McpFocusedScope) && FocusKinds.TryParse(active.McpFocusedScopeKind, out var parsed))
        {
            scopeKind = parsed; // a narrowing without a kind is not used
        }

        return new McpAccessInfo(
            active?.Name ?? string.Empty,
            active is { McpEnabled: true },
            active?.McpFocusedProject ?? string.Empty,
            scopeKind is null ? string.Empty : active!.McpFocusedScope,
            active is { McpAllowCreate: true },
            active is { McpAllowEdit: true },
            McpSettingsRules.DocumentTag,
            scopeKind);
    }

    /// <summary>The focus as a path: <c>Project › Folder › Document</c>; empty when no project is in focus.</summary>
    public string FocusText
    {
        get
        {
            if (Project.Length == 0)
            {
                return string.Empty;
            }

            var parts = Scope.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" › ", new[] { Project }.Concat(parts));
        }
    }
}

/// <summary>Reads the MCP request log as activity: which requests belong to a workspace, what kind they are, a summary.</summary>
public static class McpActivity
{
    private static readonly HashSet<string> ChangingTools = new(StringComparer.Ordinal)
    {
        "create_document", "update_document", "create_folder", "import_document",
    };

    public static McpActivityKind Classify(string tool) =>
        ChangingTools.Contains(tool) ? McpActivityKind.Change : McpActivityKind.Read;

    /// <summary>The requests of one workspace (all of them when <paramref name="workspace"/> is empty), order unchanged.</summary>
    public static IReadOnlyList<McpRequestEntry> ForWorkspace(IEnumerable<McpRequestEntry> entries, string workspace) =>
        string.IsNullOrEmpty(workspace)
            ? entries.ToList()
            : entries.Where(e => string.Equals(e.Workspace, workspace, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>
    /// The applications that called within <paramref name="window"/> (entries newest first), the most recent first, at most
    /// <paramref name="max"/>. One counts as active when its last request is not older than <paramref name="activeWithin"/>.
    /// </summary>
    public static IReadOnlyList<McpClientActivity> Clients(
        IReadOnlyList<McpRequestEntry> entries, DateTimeOffset now, TimeSpan window, TimeSpan activeWithin, int max = 3) =>
        entries
            .Where(e => e.Client.Length > 0 && now - e.Time <= window)
            .GroupBy(e => e.Client, StringComparer.Ordinal)
            .Select(g => g.First())
            .Take(max)
            .Select(e => new McpClientActivity(e.Client, e.Time, now - e.Time <= activeWithin))
            .ToList();
}
