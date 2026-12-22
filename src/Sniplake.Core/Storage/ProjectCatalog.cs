namespace Sniplake.Core.Storage;

/// <summary>A project of a workspace: its name and where its folder is (<see cref="InWorkspace"/>: below <c>projects/</c>, else registered from elsewhere).</summary>
public sealed record Project(string Name, string Folder, bool InWorkspace, bool Enabled = true)
{
    /// <summary>False when the folder is gone (an unplugged drive, a moved folder).</summary>
    public bool Exists => Directory.Exists(Folder);
}

/// <summary>
/// The projects of a workspace, wherever they are kept: the folders of the first level of <c>projects/</c> and the projects registered
/// from other places. Whoever needs to list or find a project asks here and never looks at the disk itself.
/// </summary>
public sealed class ProjectCatalog
{
    private readonly RootFolderPaths _paths;

    public ProjectCatalog(RootFolderPaths paths)
    {
        _paths = paths;
    }

    /// <summary>The projects, sorted by name. A project from elsewhere wins over a folder of the same name in <c>projects/</c>.</summary>
    public IReadOnlyList<Project> List()
    {
        var locations = _paths.Locations;
        var projects = new List<Project>();
        var root = _paths.Projects;
        if (Directory.Exists(root))
        {
            try
            {
                foreach (var directory in Directory.EnumerateDirectories(root))
                {
                    var name = Path.GetFileName(directory);
                    if (!HiddenPaths.IsHiddenName(name) && !locations.IsExternal(name))
                    {
                        projects.Add(new Project(name, directory, InWorkspace: true, !locations.IsDisabled(name)));
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // an unreadable projects folder has no projects to list
            }
        }

        foreach (var name in locations.ExternalNames)
        {
            projects.Add(new Project(name, locations.FolderOf(name), InWorkspace: false, !locations.IsDisabled(name)));
        }

        return [.. projects.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The project of that name (letter case does not matter), or null.</summary>
    public Project? Find(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? null
            : List().FirstOrDefault(p => p.Name.Equals(name.Trim(), StringComparison.CurrentCultureIgnoreCase));
}
