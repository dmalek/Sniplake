namespace Sniplake.Core.Settings;

public enum WorkspaceError
{
    None,
    NameEmpty,
    NameTaken,
    PathEmpty,
    PathNotAbsolute,
    PathTaken,
}

/// <summary>Operations on the list of workspaces stored in <see cref="AppSettings"/>.</summary>
public static class WorkspaceCatalog
{
    public const string DefaultName = "Default";

    /// <summary>
    /// Brings settings in line: every workspace gets a unique id, and there is always an active workspace if there is any workspace at all.
    /// </summary>
    public static void Normalize(AppSettings settings)
    {
        // Settings from before ids existed have none; a copied entry could repeat one. The first keeps its id.
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var workspace in settings.Workspaces)
        {
            if (string.IsNullOrWhiteSpace(workspace.Id) || !ids.Add(workspace.Id))
            {
                workspace.Id = Workspace.NewId();
                ids.Add(workspace.Id);
            }
        }

        var active = GetActive(settings);
        if (active is null && settings.Workspaces.Count > 0)
        {
            active = settings.Workspaces[0];
        }

        settings.ActiveWorkspace = active?.Name;
    }

    public static Workspace? GetActive(AppSettings settings) =>
        settings.Workspaces.FirstOrDefault(w => NameEquals(w.Name, settings.ActiveWorkspace));

    /// <summary>Makes the workspace with the given name the active one; false if there is none.</summary>
    public static bool Activate(AppSettings settings, string name)
    {
        var workspace = settings.Workspaces.FirstOrDefault(w => NameEquals(w.Name, name));
        if (workspace is null)
        {
            return false;
        }

        settings.ActiveWorkspace = workspace.Name;
        return true;
    }

    /// <summary>Checks a name/path pair; <paramref name="editing"/> is the workspace being edited (excluded from the duplicate checks).</summary>
    public static WorkspaceError Validate(AppSettings settings, string name, string path, Workspace? editing = null)
    {
        name = name.Trim();
        path = path.Trim();

        if (name.Length == 0)
        {
            return WorkspaceError.NameEmpty;
        }

        if (path.Length == 0)
        {
            return WorkspaceError.PathEmpty;
        }

        if (!Path.IsPathFullyQualified(path))
        {
            return WorkspaceError.PathNotAbsolute;
        }

        var others = settings.Workspaces.Where(w => !ReferenceEquals(w, editing)).ToList();
        if (others.Any(w => NameEquals(w.Name, name)))
        {
            return WorkspaceError.NameTaken;
        }

        var full = NormalizePath(path);
        if (others.Any(w => string.Equals(NormalizePath(w.Path), full, StringComparison.OrdinalIgnoreCase)))
        {
            return WorkspaceError.PathTaken;
        }

        return WorkspaceError.None;
    }

    /// <summary>Removes a workspace; the last one and the active one cannot be removed. Returns false if nothing was removed.</summary>
    public static bool Remove(AppSettings settings, Workspace workspace)
    {
        if (settings.Workspaces.Count <= 1 || NameEquals(workspace.Name, settings.ActiveWorkspace))
        {
            return false;
        }

        return settings.Workspaces.Remove(workspace);
    }

    /// <summary>
    /// Renames/moves a workspace, keeping the active workspace in sync. Pointing a workspace at another folder takes
    /// back its MCP permission: the permission was given for the documents in the old folder, not for whatever is in the new one.
    /// </summary>
    public static void Update(AppSettings settings, Workspace workspace, string name, string path)
    {
        var wasActive = NameEquals(workspace.Name, settings.ActiveWorkspace);
        var moved = !SamePath(workspace.Path, path);

        workspace.Name = name.Trim();
        workspace.Path = path.Trim();
        if (wasActive)
        {
            settings.ActiveWorkspace = workspace.Name;
        }

        if (moved)
        {
            workspace.McpEnabled = false;
            workspace.McpAllowCreate = false;
            workspace.McpAllowEdit = false;
            workspace.McpAllowImport = false;
            workspace.McpTagNewDocuments = false;
            workspace.McpFocusedProject = string.Empty; // so is the set of projects
            workspace.McpFocusedScope = string.Empty;
            workspace.McpFocusedScopeKind = string.Empty;
        }
    }

    private static bool SamePath(string? a, string? b)
    {
        try
        {
            return string.Equals(NormalizePath(a ?? string.Empty), NormalizePath((b ?? string.Empty).Trim()), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false; // cannot tell, so treat it as a different folder
        }
    }

    private static bool NameEquals(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string NormalizePath(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
