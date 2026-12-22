namespace Sniplake.Core.Settings;

/// <summary>
/// The project the MCP server is locked to in the active workspace (<see cref="Workspace.McpFocusedProject"/>) and the
/// folder, document or topic inside it the focus is narrowed to (<see cref="Workspace.McpFocusedScope"/> and
/// <see cref="Workspace.McpFocusedScopeKind"/>): read from and written to the settings, with a cached copy for the tree.
/// Empty means not locked: the assistant chooses itself.
/// Only the user changes it (right-click in the tree); the MCP server never writes settings.
/// </summary>
public sealed class McpProjectFocus
{
    private readonly ISettingsService _settings;
    private string _current = string.Empty;
    private string _scope = string.Empty;
    private FocusKind? _kind;

    public McpProjectFocus(ISettingsService settings)
    {
        _settings = settings;
    }

    /// <summary>Name of the locked project, or empty when the focus is not locked.</summary>
    public string Current => _current;

    /// <summary>What the focus is narrowed to inside the locked project (a path), or empty.</summary>
    public string Scope => _scope;

    /// <summary>What <see cref="Scope"/> is; null while the focus is not narrowed.</summary>
    public FocusKind? Kind => _kind;

    /// <summary>The narrowed focus as a path in projects/ ("Project/Folder/x.md"); empty when not narrowed to a folder or document.</summary>
    public string ScopeFullPath => _current.Length > 0 && _scope.Length > 0 && _kind is FocusKind.Folder or FocusKind.Document
        ? _current + "/" + _scope
        : string.Empty;

    /// <summary>Raised after the lock or its scope was set, removed or moved to a renamed project, folder or document.</summary>
    public event EventHandler? Changed;

    /// <summary>Reads the lock of the active workspace from the settings.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _settings.LoadAsync(cancellationToken);
        var workspace = WorkspaceCatalog.GetActive(settings);
        _current = workspace?.McpFocusedProject ?? string.Empty;
        (_scope, _kind) = Valid(workspace?.McpFocusedScope, workspace?.McpFocusedScopeKind);
    }

    /// <summary>A narrowing needs both a scope and a known kind; otherwise there is none.</summary>
    private static (string Scope, FocusKind? Kind) Valid(string? scope, string? kind) =>
        !string.IsNullOrEmpty(scope) && FocusKinds.TryParse(kind, out var parsed) ? (scope, parsed) : (string.Empty, null);

    /// <summary>Locks the focus on a project; an empty name removes the lock. Any narrowing is removed too.</summary>
    public Task SetAsync(string? project, CancellationToken cancellationToken = default) =>
        ChangeAsync(_ => (project?.Trim() ?? string.Empty, string.Empty, null), cancellationToken);

    /// <summary>
    /// Narrows the locked focus to a folder or document of the project (path in projects/, "Project/Folder"); a
    /// null or empty path, or one that is not inside the locked project, widens it back to the whole project.
    /// While no project is locked, a path inside a project locks that project first and narrows it to the path.
    /// </summary>
    public Task SetScopeAsync(string? fullPath, FocusKind kind, CancellationToken cancellationToken = default) =>
        ChangeAsync(
            c =>
            {
                var normalized = Normalize(fullPath);
                var project = c.Project.Length > 0 ? c.Project : ProjectOf(normalized);
                var prefix = project + "/";
                return project.Length > 0
                       && normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && normalized.Length > prefix.Length
                    ? (project, normalized[prefix.Length..], kind)
                    : (c.Project, string.Empty, null);
            },
            cancellationToken);

    /// <summary>The project a path in projects/ lies in (its first segment); empty for the project itself or an empty path.</summary>
    private static string ProjectOf(string normalizedPath)
    {
        var slash = normalizedPath.IndexOf('/');
        return slash > 0 ? normalizedPath[..slash] : string.Empty;
    }

    /// <summary>
    /// A project, or a folder or document inside it, was renamed or moved in Sniplake (paths in projects/): the
    /// lock or its narrowing follows it. Moved out of the locked project, the narrowing is removed; a project moved below
    /// another folder is no longer a project, so the lock is removed.
    /// </summary>
    public Task RenamedAsync(string oldPath, string newPath, CancellationToken cancellationToken = default) =>
        ChangeAsync(c => Follow(c, Normalize(oldPath), Normalize(newPath)), cancellationToken);

    /// <summary>A project, or a folder or document inside it, was deleted or left its project: what pointed to it is removed.</summary>
    public Task DeletedAsync(string path, CancellationToken cancellationToken = default) =>
        ChangeAsync(c => Follow(c, Normalize(path), null), cancellationToken);

    private static (string Project, string Scope, FocusKind? Kind) Follow(
        (string Project, string Scope, FocusKind? Kind) c, string oldPath, string? newPath)
    {
        if (c.Project.Length == 0 || oldPath.Length == 0)
        {
            return c;
        }

        if (!oldPath.Contains('/'))
        {
            // A project itself.
            if (!IsSame(c.Project, oldPath))
            {
                return c;
            }

            return string.IsNullOrEmpty(newPath) || newPath.Contains('/') ? (string.Empty, string.Empty, null) : (newPath, c.Scope, c.Kind);
        }

        if (c.Scope.Length == 0)
        {
            return c;
        }

        var scopePath = c.Project + "/" + c.Scope;
        if (!IsSameOrInside(scopePath, oldPath))
        {
            return c;
        }

        if (string.IsNullOrEmpty(newPath))
        {
            return (c.Project, string.Empty, null);
        }

        var moved = newPath + scopePath[oldPath.Length..];
        var prefix = c.Project + "/";
        return moved.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && moved.Length > prefix.Length
            ? (c.Project, moved[prefix.Length..], c.Kind)
            : (c.Project, string.Empty, null);
    }

    private async Task ChangeAsync(
        Func<(string Project, string Scope, FocusKind? Kind), (string Project, string Scope, FocusKind? Kind)> change, CancellationToken cancellationToken)
    {
        var settings = await _settings.LoadAsync(cancellationToken);
        if (WorkspaceCatalog.GetActive(settings) is not { } workspace)
        {
            return;
        }

        var (storedScope, storedKind) = Valid(workspace.McpFocusedScope, workspace.McpFocusedScopeKind);
        var (project, scope, kind) = change((workspace.McpFocusedProject, storedScope, storedKind));
        if (project.Length == 0 || scope.Length == 0)
        {
            scope = string.Empty;
            kind = null;
        }

        var kindKey = kind is { } k ? FocusKinds.Key(k) : string.Empty;
        if (string.Equals(project, workspace.McpFocusedProject, StringComparison.Ordinal)
            && string.Equals(scope, workspace.McpFocusedScope, StringComparison.Ordinal)
            && string.Equals(kindKey, workspace.McpFocusedScopeKind, StringComparison.Ordinal))
        {
            _current = project;
            _scope = scope;
            _kind = kind;
            return;
        }

        workspace.McpFocusedProject = project;
        workspace.McpFocusedScope = scope;
        workspace.McpFocusedScopeKind = kindKey;
        await _settings.SaveAsync(settings, cancellationToken);
        _current = project;
        _scope = scope;
        _kind = kind;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string Normalize(string? path) => (path ?? string.Empty).Replace('\\', '/').Trim().Trim('/');

    private static bool IsSame(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrInside(string path, string parent) =>
        IsSame(path, parent) || path.StartsWith(parent + "/", StringComparison.OrdinalIgnoreCase);
}
