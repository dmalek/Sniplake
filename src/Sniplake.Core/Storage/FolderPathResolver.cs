namespace Sniplake.Core.Storage;

/// <summary>
/// Maps '/'-separated paths relative to one folder of the root folder (<c>projects/</c> or <c>actions/</c>) to full paths,
/// refusing anything outside it.
/// </summary>
public sealed class FolderPathResolver
{
    private readonly Func<string> _rootProvider;
    private readonly string _name;
    private readonly ProjectLocations? _locations;

    /// <param name="rootProvider">Gives the full path of the folder (looked up on each use, as the root may change).</param>
    /// <param name="name">Name used in error messages, e.g. "projects".</param>
    /// <param name="locations">Where the projects that are outside the root are; a path whose first segment is one of them is resolved there.</param>
    public FolderPathResolver(Func<string> rootProvider, string name, ProjectLocations? locations = null)
    {
        _locations = locations;
        _rootProvider = rootProvider;
        _name = name;
    }

    /// <summary>Resolver for <c>actions/</c>.</summary>
    public static FolderPathResolver ForActions(RootFolderPaths paths) =>
        new(() => paths.Actions, RootFolderService.ActionsFolder);

    /// <summary>Resolver for <c>projects/</c>.</summary>
    public static FolderPathResolver ForProjects(RootFolderPaths paths) =>
        new(() => paths.Projects, RootFolderService.ProjectsFolder, paths.Locations);

    /// <summary>Full path of the folder.</summary>
    public string Root => Path.GetFullPath(_rootProvider());

    /// <summary>The projects whose folders are outside <see cref="Root"/>: their names and folders.</summary>
    public IReadOnlyList<(string Name, string Folder)> ExternalRoots =>
        _locations is null ? [] : [.. _locations.ExternalNames.Select(name => (name, Path.GetFullPath(_locations.FolderOf(name))))];

    /// <summary>Whether the path is the folder of a project that is outside the root (not a folder inside it).</summary>
    public bool IsExternalProject(string folderPath) => _locations?.IsExternal(folderPath) == true;

    /// <summary>Whether the path lies in a project that is switched off.</summary>
    public bool IsInDisabledProject(string path)
    {
        var normalized = Normalize(path);
        var slash = normalized.IndexOf('/');
        return _locations?.IsDisabled(slash < 0 ? normalized : normalized[..slash]) == true;
    }

    public string ResolveFolder(string folderPath)
    {
        var normalized = Normalize(folderPath);
        var root = Root;
        var relative = normalized;
        var slash = normalized.IndexOf('/');
        var first = slash < 0 ? normalized : normalized[..slash];
        if (first.Length > 0 && _locations?.IsExternal(first) == true)
        {
            root = Path.GetFullPath(_locations.FolderOf(first));
            relative = slash < 0 ? string.Empty : normalized[(slash + 1)..];
        }

        var full = Path.GetFullPath(Path.Combine(root, relative));

        var inside = full.Equals(root, StringComparison.OrdinalIgnoreCase)
                     || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        if (!inside)
        {
            throw new ArgumentException($"Path is outside the {_name} folder.", nameof(folderPath));
        }
        return full;
    }

    /// <summary>Full path of a file given by its path relative to it; the name must be a plain file name.</summary>
    public string ResolveFile(string relativePath)
    {
        var normalized = Normalize(relativePath);
        var slash = normalized.LastIndexOf('/');
        var folder = ResolveFolder(slash < 0 ? string.Empty : normalized[..slash]);
        var fileName = normalized[(slash + 1)..];

        if (fileName.Length == 0 || fileName != Path.GetFileName(fileName))
        {
            throw new ArgumentException("Invalid file name.", nameof(relativePath));
        }
        return Path.Combine(folder, fileName);
    }

    /// <summary>Uses '/' separators and no leading or trailing separator.</summary>
    public static string Normalize(string path) => path.Replace('\\', '/').Trim('/');
}
