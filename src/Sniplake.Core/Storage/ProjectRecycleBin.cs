using System.Globalization;
using System.Text;
using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

/// <summary>A deleted document in a project's recycle bin.</summary>
/// <param name="BinId">The guid that names the file (<c>.recycle-bin/&lt;guid&gt;.md</c>).</param>
/// <param name="Location">Where the document lived, relative to <c>projects/</c> (<c>CRM/Plans/plan.md</c>).</param>
public sealed record BinItem(string BinId, string Title, string Location, DateTime? DeletedAt, string FilePath)
{
    /// <summary>The name of the project the document came from (first segment of <see cref="Location"/>).</summary>
    public string Project => Location.Split('/')[0];
}

/// <summary>
/// The recycle bin of the projects: a deleted document is moved, as it is, to <c>&lt;project&gt;/.recycle-bin/&lt;guid&gt;.md</c>
/// with <c>_location</c> (where it was) and <c>_deletedAt</c> written into its header, and can be restored from there.
/// The hidden folder is outside the index, search, sharing and MCP. A deleted folder gives one item per document; the
/// folder itself is not kept (restoring re-creates the folders of the path). A project that has the bin switched off
/// (<c>recycleBin: false</c> in <c>.sniplake-project.json</c>) deletes for good. The versions of a document stay in the history
/// while it is in the bin (they are matched by <c>_id</c>) and are removed with it when it is deleted for good.
/// </summary>
public sealed class ProjectRecycleBin
{
    public const string FolderName = ".recycle-bin";

    /// <summary>The suffix a restored document gets when its place is taken: <c>plan (restored).md</c>.</summary>
    public const string RestoredSuffix = " (restored)";

    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private readonly Func<string> _projectsRootProvider;
    private readonly DocumentSerializer _serializer;
    private readonly TimeProvider _timeProvider;
    private readonly ProjectLocations? _locations;

    /// <param name="locations">Where the projects that are outside <c>projects/</c> are; none means all projects are in it.</param>
    public ProjectRecycleBin(
        Func<string> projectsRootProvider, DocumentSerializer serializer, TimeProvider? timeProvider = null, ProjectLocations? locations = null)
    {
        _locations = locations;
        _projectsRootProvider = projectsRootProvider;
        _serializer = serializer;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    private string Root => Path.GetFullPath(_projectsRootProvider());

    /// <summary>Whether deleting a document of this project (path relative to <c>projects/</c>) moves it to the bin.</summary>
    public async Task<bool> IsEnabledAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var project = ProjectOf(relativePath);
        if (project is null || !Directory.Exists(RealProjectFolder(project)))
        {
            return false;
        }

        var info = await ProjectInfoFile.ReadAsync(ProjectFolder(project), cancellationToken);
        return info?.RecycleBinEnabled ?? true;
    }

    /// <summary>Moves one document to the bin of its project; returns the item.</summary>
    public async Task<BinItem> TrashAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var normalized = FolderPathResolver.Normalize(relativePath);
        var project = ProjectOf(normalized) ?? throw new ArgumentException("A document of a project is needed.", nameof(relativePath));
        var source = FullPath(normalized);
        var document = _serializer.Parse(await File.ReadAllTextAsync(source, Utf8NoBom, cancellationToken), Path.GetFileNameWithoutExtension(source));

        var now = _timeProvider.GetLocalNow().DateTime;
        document.Location = "projects/" + normalized;
        document.Fields[DocumentHeaderKeys.DeletedAt] = now.ToString("s", CultureInfo.InvariantCulture);
        DocumentId.Ensure(document);

        var binId = Guid.NewGuid().ToString("N");
        var folder = Path.Combine(ProjectFolder(project), FolderName);
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, binId + DocumentFileName.Extension);
        var temp = target + ".tmp";
        await File.WriteAllTextAsync(temp, _serializer.Serialize(document), Utf8NoBom, cancellationToken);
        File.Move(temp, target, overwrite: true);
        File.Delete(source);

        return new BinItem(binId, document.Title, normalized, now, target);
    }

    /// <summary>Moves every document in a folder of a project (and its subfolders) to the bin, one item each; returns the items.</summary>
    public async Task<IReadOnlyList<BinItem>> TrashFolderAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        var normalized = FolderPathResolver.Normalize(folderPath);
        var folder = FullPath(normalized);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var trashed = new List<BinItem>();
        var files = Directory.EnumerateFiles(folder, "*" + DocumentFileName.Extension, SearchOption.AllDirectories).ToList();
        foreach (var file in files)
        {
            var relative = (normalized.Length == 0 ? string.Empty : normalized + "/") + Path.GetRelativePath(folder, file).Replace('\\', '/');
            if (HiddenPaths.IsHidden(relative))
            {
                continue;
            }

            trashed.Add(await TrashAsync(relative, cancellationToken));
        }
        return trashed;
    }

    /// <summary>The items in the bin of a project, newest deletion first.</summary>
    public async Task<IReadOnlyList<BinItem>> ListAsync(string project, CancellationToken cancellationToken = default)
    {
        var folder = Path.Combine(ProjectFolder(project), FolderName);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var items = new List<BinItem>();
        foreach (var file in Directory.EnumerateFiles(folder, "*" + DocumentFileName.Extension))
        {
            try
            {
                var document = _serializer.Parse(await File.ReadAllTextAsync(file, Utf8NoBom, cancellationToken), "document");
                var location = document.Location is { Length: > 0 } l && l.StartsWith("projects/", StringComparison.Ordinal)
                    ? l["projects/".Length..]
                    : null;
                if (location is null)
                {
                    continue; // not a document the bin put here
                }

                DateTime? deleted = document.Fields.TryGetValue(DocumentHeaderKeys.DeletedAt, out var raw)
                                    && DateTime.TryParse(raw?.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
                    ? at
                    : null;
                items.Add(new BinItem(Path.GetFileNameWithoutExtension(file), document.Title, location, deleted, file));
            }
            catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
            {
                // a damaged file is skipped
            }
        }

        return items.OrderByDescending(i => i.DeletedAt ?? DateTime.MinValue).ToList();
    }

    /// <summary>
    /// A project from elsewhere was renamed (<see cref="ProjectRegistry.RenameAsync"/>): the items in its bin remember where they lived
    /// under the old name, so their place is changed to the new one; call it after the rename, with the new name.
    /// </summary>
    public async Task RenameProjectAsync(string oldName, string newName, CancellationToken cancellationToken = default)
    {
        foreach (var item in await ListAsync(newName, cancellationToken))
        {
            var first = item.Location.Split('/')[0];
            if (!first.Equals(oldName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var document = _serializer.Parse(await File.ReadAllTextAsync(item.FilePath, Utf8NoBom, cancellationToken), "document");
            document.Location = "projects/" + newName + item.Location[first.Length..];
            var temp = item.FilePath + ".tmp";
            await File.WriteAllTextAsync(temp, _serializer.Serialize(document), Utf8NoBom, cancellationToken);
            File.Move(temp, item.FilePath, overwrite: true);
        }
    }

    /// <summary>The text of a deleted document (without its header), for showing it read-only; null if it cannot be read.</summary>
    public async Task<string?> ReadContentAsync(BinItem item, CancellationToken cancellationToken = default)
    {
        try
        {
            return _serializer.Parse(await File.ReadAllTextAsync(item.FilePath, Utf8NoBom, cancellationToken), "document").Content;
        }
        catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The deleted document with its header (dates, authors, tags, status), for its properties; null if it cannot be read.</summary>
    public async Task<Document?> ReadDocumentAsync(BinItem item, CancellationToken cancellationToken = default)
    {
        try
        {
            var document = _serializer.Parse(await File.ReadAllTextAsync(item.FilePath, Utf8NoBom, cancellationToken), "document");
            return document;
        }
        catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The number of items in the bin of a project.</summary>
    public int Count(string project)
    {
        var folder = Path.Combine(ProjectFolder(project), FolderName);
        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*" + DocumentFileName.Extension).Count() : 0;
    }

    /// <summary>
    /// Puts a document back where it was; missing folders are created. When the place is taken the document gets the suffix
    /// <see cref="RestoredSuffix"/>: nothing is ever overwritten. Status, flag, tags and history stay with it.
    /// Returns the path of the restored document relative to <c>projects/</c>.
    /// </summary>
    public async Task<string> RestoreAsync(BinItem item, CancellationToken cancellationToken = default)
    {
        var document = _serializer.Parse(await File.ReadAllTextAsync(item.FilePath, Utf8NoBom, cancellationToken), "document");
        var normalized = FolderPathResolver.Normalize(item.Location);
        var slash = normalized.LastIndexOf('/');
        var folderRelative = slash < 0 ? string.Empty : normalized[..slash];
        var stem = Path.GetFileNameWithoutExtension(normalized[(slash + 1)..]);

        var folder = FullPath(folderRelative);
        Directory.CreateDirectory(folder);

        var name = stem + DocumentFileName.Extension;
        for (var number = 1; File.Exists(Path.Combine(folder, name)); number++)
        {
            name = stem + RestoredSuffix + (number == 1 ? string.Empty : " " + number) + DocumentFileName.Extension;
        }

        document.Location = null;
        document.Fields.Remove(DocumentHeaderKeys.DeletedAt);
        var target = Path.Combine(folder, name);
        var temp = target + ".tmp";
        await File.WriteAllTextAsync(temp, _serializer.Serialize(document), Utf8NoBom, cancellationToken);
        File.Move(temp, target, overwrite: false);
        File.Delete(item.FilePath);

        return folderRelative.Length == 0 ? name : folderRelative + "/" + name;
    }

    /// <summary>Deletes an item for good, together with its versions in the project's history.</summary>
    public async Task DeletePermanentlyAsync(BinItem item, CancellationToken cancellationToken = default)
    {
        string? id = null;
        try
        {
            id = DocumentId.Get(_serializer.Parse(await File.ReadAllTextAsync(item.FilePath, Utf8NoBom, cancellationToken), "document"));
        }
        catch (Exception ex) when (ex is DocumentFormatException or IOException)
        {
            // an unreadable item is deleted without its versions
        }

        File.Delete(item.FilePath);
        if (id is not null)
        {
            await new ProjectHistory(() => Root, rootIsProject: false, _serializer, HistoryAuthorKind.User, _timeProvider, _locations)
                .DeleteVersionsOfAsync(ProjectFolder(item.Project), id, cancellationToken);
        }
    }

    /// <summary>Deletes everything in the bin of a project for good; returns how many items went.</summary>
    public async Task<int> EmptyAsync(string project, CancellationToken cancellationToken = default)
    {
        var items = await ListAsync(project, cancellationToken);
        foreach (var item in items)
        {
            await DeletePermanentlyAsync(item, cancellationToken);
        }
        return items.Count;
    }

    /// <summary>Deletes for good what has been in the bin of a project longer than <paramref name="days"/> (0 or less: nothing).</summary>
    public async Task<int> PurgeExpiredAsync(string project, int days, CancellationToken cancellationToken = default)
    {
        if (days <= 0)
        {
            return 0;
        }

        var limit = _timeProvider.GetLocalNow().DateTime.AddDays(-days);
        var expired = (await ListAsync(project, cancellationToken)).Where(i => i.DeletedAt is { } at && at < limit).ToList();
        foreach (var item in expired)
        {
            await DeletePermanentlyAsync(item, cancellationToken);
        }
        return expired.Count;
    }

    /// <summary>The projects of <c>projects/</c> (folders of the first level, without hidden ones).</summary>
    public IReadOnlyList<string> Projects()
    {
        var root = Root;
        var projects = Directory.Exists(root)
            ? Directory.EnumerateDirectories(root).Select(d => Path.GetFileName(d)).Where(n => !HiddenPaths.IsHiddenName(n)).ToList()
            : [];

        // The projects that are elsewhere count too, and win over a folder of the same name in the root.
        foreach (var name in _locations?.ExternalNames ?? [])
        {
            projects.RemoveAll(p => p.Equals(name, StringComparison.OrdinalIgnoreCase));
            projects.Add(name);
        }

        return projects;
    }

    /// <summary>Where the project's recycle bin, history and <c>.sniplake-project.json</c> are (not its documents; see <see cref="ProjectLocations.DataFolderOf"/>).</summary>
    private string ProjectFolder(string project) =>
        _locations is null ? Path.Combine(Root, project) : _locations.DataFolderIn(Root, project);

    /// <summary>The folder of the project itself, where its documents are.</summary>
    private string RealProjectFolder(string project) =>
        _locations is null ? Path.Combine(Root, project) : _locations.FolderIn(Root, project);

    private string FullPath(string relativePath) =>
        _locations is null
            ? Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar))
            : _locations.FullPathIn(Root, relativePath);

    private static string? ProjectOf(string relativePath)
    {
        var normalized = FolderPathResolver.Normalize(relativePath);
        var slash = normalized.IndexOf('/');
        return slash <= 0 ? null : normalized[..slash];
    }
}
