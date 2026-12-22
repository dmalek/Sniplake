namespace Sniplake.Core.Storage;

public interface IRootFolderService
{
    /// <summary>True when the path exists as a directory.</summary>
    bool Exists(string rootPath);

    /// <summary>
    /// Creates the root folder, its projects/templates/actions subfolders
    /// and the default template if missing. Existing files are never overwritten.
    /// </summary>
    Task EnsureStructureAsync(string rootPath, CancellationToken cancellationToken = default);
}
