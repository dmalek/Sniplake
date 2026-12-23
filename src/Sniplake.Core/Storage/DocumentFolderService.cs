namespace Sniplake.Core.Storage;

public sealed class DocumentFolderService : IDocumentFolderService
{

    private static readonly char[] InvalidNameChars = Path.GetInvalidFileNameChars();

    private readonly FolderPathResolver _resolver;
    private readonly FolderTemplateAssignments _templateAssignments;
    private readonly FolderInfoService? _folderInfos;

    /// <param name="folderInfos">Keeps the properties of the folders (name, colour...) in step when a folder is renamed, moved or deleted; null where folders are never changed.</param>
    public DocumentFolderService(
        FolderPathResolver resolver, FolderTemplateAssignments templateAssignments, FolderInfoService? folderInfos = null)
    {
        _resolver = resolver;
        _templateAssignments = templateAssignments;
        _folderInfos = folderInfos;
    }

    public Task<IReadOnlyList<string>> ListAsync(CancellationToken cancellationToken = default)
    {
        var external = _resolver.ExternalRoots;
        var folders = new List<string>();
        if (Directory.Exists(_resolver.Root))
        {
            var root = _resolver.Root;
            folders.AddRange(Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                .Select(dir => Path.GetRelativePath(root, dir).Replace('\\', '/'))
                .Where(path => !external.Any(e => path.Equals(e.Name, StringComparison.OrdinalIgnoreCase)
                                                  || path.StartsWith(e.Name + "/", StringComparison.OrdinalIgnoreCase))));
        }

        // A project that is elsewhere is a folder of its own name, with its folders below it.
        foreach (var (name, folder) in external)
        {
            folders.Add(name); // listed even when the folder is gone, so the person can still see it and take it out of the workspace
            if (!Directory.Exists(folder))
            {
                continue;
            }

            folders.AddRange(Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories)
                .Select(dir => name + "/" + Path.GetRelativePath(folder, dir).Replace('\\', '/')));
        }

        IReadOnlyList<string> result = folders
            .Where(path => !HiddenPaths.IsHidden(path))
            .Where(path => !path.Contains('/') || !_resolver.IsInDisabledProject(path)) // a switched-off project is only its name
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return Task.FromResult(result);
    }

    /// <summary>A first-level folder of <c>projects/</c>: it is a project and carries a <c>.sniplake-project.json</c>.</summary>
    private bool IsProjectFolder(string normalizedPath) =>
        FolderTemplateAssignments.IsProject(normalizedPath);

    public async Task CreateAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        var normalized = FolderPathResolver.Normalize(folderPath);
        if (normalized.Length == 0)
        {
            throw new ArgumentException("Folder path must not be empty.", nameof(folderPath));
        }
        ValidateSegments(normalized);

        var full = _resolver.ResolveFolder(normalized);
        if (Directory.Exists(full))
        {
            throw new IOException($"Folder '{normalized}' already exists.");
        }

        Directory.CreateDirectory(full);
        if (IsProjectFolder(normalized))
        {
            await ProjectInfoFile.WriteAsync(full, new ProjectInfo(normalized), cancellationToken);
        }
    }

    public Task EnsureAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        var normalized = FolderPathResolver.Normalize(folderPath);
        ValidateSegments(normalized);

        Directory.CreateDirectory(_resolver.ResolveFolder(normalized));
        return Task.CompletedTask;
    }

    public async Task<string> RenameAsync(string folderPath, string newName, CancellationToken cancellationToken = default)
    {
        var source = RequireExistingNonRoot(folderPath, out var sourcePath);
        ValidateName(newName);

        var target = Join(ParentOf(sourcePath), newName.Trim());
        MoveFolder(source, sourcePath, target);
        await _templateAssignments.MoveAsync(sourcePath, target, cancellationToken);
        await MoveFolderInfosAsync(sourcePath, target, cancellationToken);
        if (IsProjectFolder(target))
        {
            // A name that still follows the folder name follows the rename; a name the user chose stays.
            var full = _resolver.ResolveFolder(target);
            var info = await ProjectInfoFile.ReadAsync(full, cancellationToken);
            if (info is not null && info.Name.Equals(sourcePath, StringComparison.OrdinalIgnoreCase))
            {
                await ProjectInfoFile.WriteAsync(full, info with { Name = target }, cancellationToken);
            }
        }
        return target;
    }

    public async Task<string> MoveAsync(string folderPath, string newParentPath, CancellationToken cancellationToken = default)
    {
        var source = RequireExistingNonRoot(folderPath, out var sourcePath);
        var parent = FolderPathResolver.Normalize(newParentPath);
        ValidateSegments(parent);

        var parentFull = _resolver.ResolveFolder(parent);
        if (!Directory.Exists(parentFull))
        {
            throw new DirectoryNotFoundException($"Folder '{parent}' does not exist.");
        }
        if (parent.Equals(sourcePath, StringComparison.OrdinalIgnoreCase)
            || parent.StartsWith(sourcePath + "/", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A folder cannot be moved into itself.", nameof(newParentPath));
        }

        if (IsProjectFolder(sourcePath))
        {
            throw new InvalidOperationException("A project always stays in the Projects folder.");
        }

        var target = Join(parent, LastSegment(sourcePath));
        MoveFolder(source, sourcePath, target);
        await _templateAssignments.MoveAsync(sourcePath, target, cancellationToken);
        await MoveFolderInfosAsync(sourcePath, target, cancellationToken);
        return target;
    }

    public async Task DeleteAsync(string folderPath, bool deleteContents = false, CancellationToken cancellationToken = default)
    {
        var full = RequireExistingNonRoot(folderPath, out var normalized);

        // The project file is not content: a project without documents is empty.
        if (!deleteContents && Directory.EnumerateFileSystemEntries(full)
                .Any(entry => !(IsProjectFolder(normalized) && Path.GetFileName(entry).Equals(ProjectInfoFile.FileName, StringComparison.OrdinalIgnoreCase))))
        {
            throw new IOException("Folder is not empty.");
        }

        await DeleteDirectoryAsync(full, deleteContents || IsProjectFolder(normalized), cancellationToken);
        await _templateAssignments.RemoveAsync(normalized, cancellationToken);
        if (_folderInfos is not null)
        {
            await _folderInfos.RemoveAsync(normalized, cancellationToken);
        }
    }

    private Task MoveFolderInfosAsync(string source, string target, CancellationToken cancellationToken) =>
        _folderInfos is null ? Task.CompletedTask : _folderInfos.MoveAsync(source, target, cancellationToken);

    /// <summary>
    /// Deletes a folder from the bottom up, entry by entry. A recursive <see cref="Directory.Delete(string, bool)"/>
    /// fails on OneDrive folders (read-only, reparse points: "access denied" or "directory is not empty"), so every
    /// file and folder is removed on its own, clearing the read-only flag when needed, with a few retries for short
    /// locks by a sync client or indexer.
    /// </summary>
    private static async Task DeleteDirectoryAsync(string full, bool recursive, CancellationToken cancellationToken)
    {
        if (recursive)
        {
            var entries = Directory.EnumerateFileSystemEntries(full, "*", SearchOption.AllDirectories)
                .OrderByDescending(path => path.Length) // children are always longer than their parent
                .ToList();
            foreach (var entry in entries)
            {
                await DeleteEntryAsync(entry, cancellationToken);
            }
        }

        await DeleteEntryAsync(full, cancellationToken);
    }

    private static async Task DeleteEntryAsync(string path, CancellationToken cancellationToken)
    {
        const int attempts = 5;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                ClearReadOnlyFlag(path);
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, recursive: false);
                }
                else
                {
                    File.Delete(path);
                }
                return;
            }
            catch (Exception ex) when (attempt < attempts && ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(200 * attempt, cancellationToken);
            }
        }
    }

    private static void ClearReadOnlyFlag(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: the delete that follows reports the real problem.
        }
    }

    private void MoveFolder(string sourceFull, string sourcePath, string targetPath)
    {
        var targetFull = _resolver.ResolveFolder(targetPath);

        if (targetPath.Equals(sourcePath, StringComparison.Ordinal))
        {
            return; // nothing to do
        }

        if (targetPath.Equals(sourcePath, StringComparison.OrdinalIgnoreCase))
        {
            // Only the letter case changes: go through a temporary name, as the paths are "equal" on Windows.
            var temp = sourceFull + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            Directory.Move(sourceFull, temp);
            Directory.Move(temp, targetFull);
            return;
        }

        if (Directory.Exists(targetFull) || File.Exists(targetFull))
        {
            throw new IOException($"'{targetPath}' already exists.");
        }
        MoveDirectory(sourceFull, targetFull);
    }

    /// <summary>Moves a folder; between two drives (a project that is elsewhere) it is copied and the old one deleted.</summary>
    private static void MoveDirectory(string sourceFull, string targetFull)
    {
        if (string.Equals(Path.GetPathRoot(sourceFull), Path.GetPathRoot(targetFull), StringComparison.OrdinalIgnoreCase))
        {
            Directory.Move(sourceFull, targetFull);
            return;
        }

        CopyDirectory(sourceFull, targetFull);
        Directory.Delete(sourceFull, recursive: true);
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }

    private string RequireExistingNonRoot(string folderPath, out string normalized)
    {
        normalized = FolderPathResolver.Normalize(folderPath);
        if (normalized.Length == 0)
        {
            throw new ArgumentException("The top-level folder cannot be changed.", nameof(folderPath));
        }

        if (_resolver.IsExternalProject(normalized))
        {
            // Its folder belongs to the user, not to the workspace: such a project is taken out of the workspace, not renamed, moved or deleted.
            throw new InvalidOperationException("A project outside the workspace cannot be renamed, moved or deleted here.");
        }

        var full = _resolver.ResolveFolder(normalized);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException($"Folder '{normalized}' does not exist.");
        }
        return full;
    }

    private static void ValidateSegments(string normalizedPath)
    {
        if (normalizedPath.Length == 0)
        {
            return;
        }
        foreach (var segment in normalizedPath.Split('/'))
        {
            ValidateName(segment);
        }
    }

    private static void ValidateName(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0
            || HiddenPaths.IsHiddenName(trimmed) // also covers "." and ".."; hidden folders belong to the application
            || trimmed.IndexOfAny(InvalidNameChars) >= 0
            || trimmed.EndsWith('.'))
        {
            throw new ArgumentException($"'{name}' is not a valid folder name.", nameof(name));
        }
    }

    private static string ParentOf(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    private static string LastSegment(string path) => path[(path.LastIndexOf('/') + 1)..];

    private static string Join(string parent, string name) => parent.Length == 0 ? name : parent + "/" + name;
}
