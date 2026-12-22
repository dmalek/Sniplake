using Sniplake.Core.Localization;

namespace Sniplake.Core.Storage;

/// <summary>
/// Keeps the list of projects of a workspace in <c>.sniplake-workspace.json</c> (see <see cref="WorkspaceProjectEntry"/>): adds a folder from
/// elsewhere as a project, takes it out again (only the entry: the folder and its documents are never touched) and switches a project on
/// or off. Only the user does this, in Sniplake; the MCP server only reads the list.
/// </summary>
public static class ProjectRegistry
{
    /// <summary>The name a folder is offered under: its own name, or empty when that is not a valid project name.</summary>
    public static string SuggestName(string folder)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        return ProjectLocations.IsValidName(name) ? name : string.Empty;
    }

    /// <summary>Registers a folder as a project of the workspace, wherever it is.</summary>
    /// <exception cref="InvalidOperationException">The name or the folder cannot be used (the message says why, in the language of the UI).</exception>
    public static async Task AddAsync(RootFolderPaths paths, string name, string folder, CancellationToken cancellationToken = default)
    {
        name = name.Trim();
        if (!ProjectLocations.IsValidName(name))
        {
            throw new InvalidOperationException(Loc.T("project.err.name"));
        }

        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
        {
            throw new InvalidOperationException(Loc.T("project.err.folderMissing"));
        }

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (new ProjectCatalog(paths).Find(name) is not null)
        {
            throw new InvalidOperationException(Loc.F("project.err.nameTaken", name));
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(paths.Root));
        if (Overlap(full, root))
        {
            throw new InvalidOperationException(Loc.T("project.err.inWorkspace"));
        }

        if (paths.Locations.External.Any(p => Overlap(full, Path.TrimEndingDirectorySeparator(p.Path))))
        {
            throw new InvalidOperationException(Loc.T("project.err.folderUsed"));
        }

        // Relative to the workspace when it can be (the list then still works when both move together), else absolute.
        var relative = Path.GetRelativePath(root, full);
        var path = Path.IsPathFullyQualified(relative) ? full : relative.Replace('\\', '/');
        await ChangeAsync(paths, list => list.Add(new WorkspaceProjectEntry(name, path, DataFolder: NewDataFolder(name))), cancellationToken);
    }

    /// <summary>The name of a new data folder: the project's name and a short unique part, chosen once and never changed.</summary>
    private static string NewDataFolder(string name) => name + "_" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>Takes a project from elsewhere out of the workspace; its folder stays where it is.</summary>
    public static Task RemoveAsync(RootFolderPaths paths, string name, CancellationToken cancellationToken = default) =>
        ChangeAsync(paths, list => list.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)), cancellationToken);

    /// <summary>
    /// Renames a project from elsewhere: only the name it is used under in the workspace changes (the first segment of the paths of its
    /// documents); its folder and its data folder keep their names. Whoever keeps the old name somewhere (the recycle bin items, the
    /// default templates, the AI focus) must follow, see <see cref="ProjectRecycleBin.RenameProjectAsync"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The name cannot be used, or the project is not one from elsewhere.</exception>
    public static async Task RenameAsync(RootFolderPaths paths, string name, string newName, CancellationToken cancellationToken = default)
    {
        newName = newName.Trim();
        if (!ProjectLocations.IsValidName(newName))
        {
            throw new InvalidOperationException(Loc.T("project.err.name"));
        }

        var taken = new ProjectCatalog(paths).Find(newName);
        if (taken is not null && !taken.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(Loc.F("project.err.nameTaken", newName));
        }

        await ChangeAsync(paths, list =>
        {
            var index = list.FindIndex(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (index < 0 || list[index].Path.Length == 0)
            {
                throw new InvalidOperationException("Only a project from elsewhere can be renamed this way.");
            }

            list[index] = list[index] with { Name = newName };
        }, cancellationToken);
    }

    /// <summary>Switches a project on or off. An off project stays in the list but nothing of it is loaded.</summary>
    public static Task SetEnabledAsync(RootFolderPaths paths, string name, bool enabled, CancellationToken cancellationToken = default) =>
        ChangeAsync(paths, list =>
        {
            var index = list.FindIndex(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var entry = index < 0 ? new WorkspaceProjectEntry(name) : list[index];
            entry = entry with { Enabled = enabled };
            if (index >= 0)
            {
                list.RemoveAt(index);
            }

            if (!enabled || entry.Path.Length > 0)
            {
                list.Add(entry); // a project in projects/ that is on needs no entry
            }
        }, cancellationToken);

    private static async Task ChangeAsync(RootFolderPaths paths, Action<List<WorkspaceProjectEntry>> change, CancellationToken cancellationToken)
    {
        var list = (await WorkspaceMarker.ReadProjectsAsync(paths.Root, cancellationToken)).ToList();
        change(list);
        if (!await WorkspaceMarker.WriteProjectsAsync(paths.Root, list, cancellationToken))
        {
            throw new InvalidOperationException(Loc.T("project.err.notSaved"));
        }

        paths.Locations.Apply(list);
    }

    private static bool Overlap(string a, string b) =>
        a.Equals(b, StringComparison.OrdinalIgnoreCase)
        || a.StartsWith(b + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
        || b.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
