using Sniplake.Core.Settings;

namespace Sniplake.Core.Storage;

/// <summary>
/// Says where the folder of a project is. A project is either inside the workspace (<c>projects/&lt;name&gt;</c>) or an
/// <see cref="ExternalProject"/> registered for the workspace; the rest of the code only knows the name of the project and the paths
/// relative to <c>projects/</c>, and asks here when it needs the folder on the disk.
/// </summary>
public sealed class ProjectLocations
{
    private readonly RootFolderPaths _paths;
    private volatile IReadOnlyDictionary<string, string> _external = new Dictionary<string, string>();

    public ProjectLocations(RootFolderPaths paths)
    {
        _paths = paths;
    }

    private volatile IReadOnlySet<string> _disabled = new HashSet<string>();

    /// <summary>The projects that are outside the workspace, with the full path of their folders.</summary>
    public IReadOnlyList<ExternalProject> External =>
        [.. _external.Select(p => new ExternalProject(p.Key, p.Value, _dataFolders.GetValueOrDefault(p.Key, string.Empty)))];

    /// <summary>The folder inside <c>projects/</c> that holds the data folders of the projects from elsewhere (hidden, so it is no project).</summary>
    public const string ExternalDataRoot = ".external";

    private volatile IReadOnlyDictionary<string, string> _dataFolders = new Dictionary<string, string>();

    /// <summary>Whether the project is switched off: it stays listed but nothing of it is loaded.</summary>
    public bool IsDisabled(string project) => _disabled.Contains(FolderPathResolver.Normalize(project));

    /// <summary>
    /// Takes the projects of the list in <c>.sniplake-workspace.json</c>: those with a path are outside <c>projects/</c> (a relative path counts
    /// from the root of the workspace), and those that are not enabled are switched off.
    /// </summary>
    public void Apply(IEnumerable<WorkspaceProjectEntry>? entries)
    {
        var list = (entries ?? []).Where(e => IsValidName(e.Name)).ToList();
        Set(list.Where(e => e.Path.Length > 0).Select(e =>
            new ExternalProject(e.Name, Path.IsPathFullyQualified(e.Path) ? e.Path : Path.GetFullPath(e.Path, _paths.Root), e.DataFolder)));
        _disabled = new HashSet<string>(list.Where(e => !e.Enabled).Select(e => e.Name), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The names of the projects that are outside the workspace, sorted.</summary>
    public IReadOnlyList<string> ExternalNames => [.. _external.Keys.Order(StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>
    /// Replaces the registered external projects. An entry with a name that is not a plain folder name, or with a path that is
    /// not absolute, is ignored, and so is a repeated name (the first one counts).
    /// </summary>
    public void Set(IEnumerable<ExternalProject>? projects)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var project in projects ?? [])
        {
            if (IsValidName(project.Name) && Path.IsPathFullyQualified(project.Path ?? string.Empty) && map.TryAdd(project.Name, Path.GetFullPath(project.Path!))
                && IsValidName(project.DataFolder))
            {
                data[project.Name] = project.DataFolder;
            }
        }

        _external = map;
        _dataFolders = data;
    }

    /// <summary>
    /// The folder that keeps a project's <c>.sniplake-project.json</c>, history and recycle bin: for a project from elsewhere that has one, its
    /// data folder in <c>projects/.external/</c> (so its own folder stays clean), otherwise the project's folder itself.
    /// </summary>
    public string DataFolderOf(string project) => DataFolderIn(_paths.Projects, project);

    /// <summary>Like <see cref="DataFolderOf"/>, with the folder of <c>projects/</c> given (<paramref name="root"/>).</summary>
    public string DataFolderIn(string root, string project)
    {
        var name = FolderPathResolver.Normalize(project);
        return _dataFolders.TryGetValue(name, out var data) && _external.ContainsKey(name)
            ? Path.Combine(root, ExternalDataRoot, data)
            : FolderIn(root, name);
    }

    /// <summary>Whether the project is outside the workspace.</summary>
    public bool IsExternal(string project) => _external.ContainsKey(FolderPathResolver.Normalize(project));

    /// <summary>The full path of the project's folder, wherever it is (the project does not have to exist yet).</summary>
    public string FolderOf(string project)
    {
        var name = FolderPathResolver.Normalize(project);
        return _external.TryGetValue(name, out var path) ? path : Path.Combine(_paths.Projects, name);
    }

    /// <summary>The folder of a project: its own place when it is outside the workspace, else the folder of that name in <paramref name="root"/>.</summary>
    public string FolderIn(string root, string project)
    {
        var name = FolderPathResolver.Normalize(project);
        return _external.TryGetValue(name, out var path) ? path : Path.Combine(root, name);
    }

    /// <summary>The full path of a document or folder given by its path relative to <c>projects/</c> (<paramref name="root"/>).</summary>
    public string FullPathIn(string root, string relativePath)
    {
        var normalized = FolderPathResolver.Normalize(relativePath);
        var slash = normalized.IndexOf('/');
        var first = slash < 0 ? normalized : normalized[..slash];
        if (!_external.TryGetValue(first, out var folder))
        {
            return Path.Combine(root, normalized.Replace('/', Path.DirectorySeparatorChar));
        }

        return slash < 0 ? folder : Path.Combine(folder, normalized[(slash + 1)..].Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>A project name is one plain folder name, never a path; a name starting with a dot is hidden.</summary>
    public static bool IsValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name == name.Trim() && !name.StartsWith('.')
        && name.IndexOfAny(['/', '\\']) < 0 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
}
