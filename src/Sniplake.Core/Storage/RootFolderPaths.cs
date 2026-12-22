namespace Sniplake.Core.Storage;

/// <summary>
/// Holds the configured root folder and exposes the paths of its subfolders.
/// Set once at startup, after the root folder has been chosen.
/// </summary>
public sealed class RootFolderPaths
{
    private string? _root;

    public RootFolderPaths()
    {
        Locations = new ProjectLocations(this);
    }

    /// <summary>Where the folders of the projects are: inside <see cref="Projects"/> or, for external projects, elsewhere.</summary>
    public ProjectLocations Locations { get; }

    public string Root => _root ?? throw new InvalidOperationException("Root folder has not been set yet.");

    public string Projects => Path.Combine(Root, RootFolderService.ProjectsFolder);

    public string Actions => Path.Combine(Root, RootFolderService.ActionsFolder);

    public string Templates => Path.Combine(Root, RootFolderService.TemplatesFolder);

    public string Meta => Path.Combine(Root, RootFolderService.MetaFolder);

    public void Set(string root) => _root = root;
}
