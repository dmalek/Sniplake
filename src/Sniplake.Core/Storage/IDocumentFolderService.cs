namespace Sniplake.Core.Storage;

/// <summary>
/// Manages the folder tree. Folder paths are relative to it and use '/' as
/// separator; the empty path is the top level. Operations fail with <see cref="IOException"/> on conflicts
/// and with <see cref="ArgumentException"/> on invalid names or paths.
/// </summary>
public interface IDocumentFolderService
{
    /// <summary>All folders at any depth (including empty ones), sorted by path.</summary>
    Task<IReadOnlyList<string>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates a folder and any missing parents; fails if the folder already exists.</summary>
    Task CreateAsync(string folderPath, CancellationToken cancellationToken = default);

    /// <summary>Creates the folder (and any missing parents) if it does not exist yet; the top level always exists.</summary>
    Task EnsureAsync(string folderPath, CancellationToken cancellationToken = default);

    /// <summary>Renames the last segment of the folder. Returns the new path.</summary>
    Task<string> RenameAsync(string folderPath, string newName, CancellationToken cancellationToken = default);

    /// <summary>Moves the folder into another folder (empty = top level). Returns the new path.</summary>
    Task<string> MoveAsync(string folderPath, string newParentPath, CancellationToken cancellationToken = default);

    /// <summary>Deletes a folder. A non-empty folder is only deleted when <paramref name="deleteContents"/> is true.</summary>
    Task DeleteAsync(string folderPath, bool deleteContents = false, CancellationToken cancellationToken = default);
}
