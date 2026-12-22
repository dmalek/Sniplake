using System.Text;
using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

/// <summary>Who made the change a version holds: the person in Sniplake, an MCP client, or someone outside both.</summary>
public enum HistoryAuthorKind
{
    User,
    Mcp,
    External,
}

/// <summary>One saved state of a document, kept in the project's <c>.history</c> folder.</summary>
/// <param name="VersionId">The guid that names the file (<c>.history/&lt;guid&gt;.md</c>); every version has its own.</param>
/// <param name="DocumentId">The <c>_id</c> of the document this is a version of.</param>
/// <param name="Updated">When the document was saved in this state.</param>
/// <param name="Author">The signature of the saver (<c>_updatedBy</c>); empty when unknown.</param>
public sealed record HistoryVersion(
    string VersionId, string DocumentId, DateTime? Updated, string Author, HistoryAuthorKind Kind, string FilePath);

/// <summary>
/// Keeps every saved state of the documents of a project as a full copy in
/// <c>&lt;project&gt;/.history/&lt;document id&gt;_&lt;UTC time&gt;.md</c> (the hidden folder is outside the index, search,
/// sharing and MCP). The id and the time are in the name, so the versions of a document are found, counted, moved and deleted
/// without opening any file; only listing them for display reads them, for that one document. The copy is the document as it
/// was written, with <see cref="DocumentHeaderKeys.HistoryKind"/> added. Only projects whose <c>.sniplake-project.json</c> does not turn
/// <c>history</c> off are recorded.
/// </summary>
/// <remarks>
/// A save by the same person within <see cref="MergeWindow"/> of the previous version replaces that version instead of
/// adding one; a save through MCP always adds its own. A state changed outside the app and the server is kept as an
/// "external" version before the next save, so nothing a save overwrites is lost. Per document at most
/// <see cref="MaxVersions"/> versions are kept and none older than <see cref="MaxAge"/> (the newest always stays).
/// </remarks>
public sealed class ProjectHistory
{
    public const string FolderName = ".history";
    public const int MaxVersions = 50;

    public static readonly TimeSpan MergeWindow = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(90);

    /// <summary>Sortable and in UTC, so the order of the names is the order in time whatever the time zone or daylight saving.</summary>
    private const string TimeFormat = "yyyyMMdd'T'HHmmssfff";

    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private static readonly AsyncLocal<bool> NoMergeScope = new();

    private readonly Func<string> _rootProvider;
    private readonly bool _rootIsProject;
    private readonly ProjectLocations? _locations;
    private readonly string? _dataFolder;
    private readonly DocumentSerializer _serializer;
    private readonly HistoryAuthorKind _kind;
    private readonly TimeProvider _timeProvider;

    /// <param name="rootProvider">Full path of the folder the repository works in (<c>projects/</c>, or one project folder).</param>
    /// <param name="rootIsProject">True when that folder is a project itself (the MCP server, limited to one project).</param>
    /// <param name="kind">Who the saves through this instance are made by: the person or an MCP client.</param>
    /// <param name="locations">Where the projects that are outside the root are; none means all projects are in the root.</param>
    /// <param name="dataFolder">With <paramref name="rootIsProject"/>: where the history is kept when it is not the project folder itself.</param>
    public ProjectHistory(
        Func<string> rootProvider, bool rootIsProject, DocumentSerializer serializer, HistoryAuthorKind kind,
        TimeProvider? timeProvider = null, ProjectLocations? locations = null, string? dataFolder = null)
    {
        _dataFolder = dataFolder;
        _locations = locations;
        _rootProvider = rootProvider;
        _rootIsProject = rootIsProject;
        _serializer = serializer;
        _kind = kind;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// While the returned scope is open, saves through this process add a version of their own even when they would merge
    /// (a restore must not replace the state it came from).
    /// </summary>
    public static IDisposable SuppressMerge()
    {
        NoMergeScope.Value = true;
        return new Scope();
    }

    private sealed class Scope : IDisposable
    {
        public void Dispose() => NoMergeScope.Value = false;
    }

    /// <summary>Full path of the folder that keeps the history of the project a document (path relative to the root) belongs to: the project folder, or its data folder when it is from elsewhere; null outside a project.</summary>
    public string? ProjectFolderOf(string relativePath)
    {
        var root = Path.GetFullPath(_rootProvider());
        if (_rootIsProject)
        {
            return _dataFolder is null ? root : Path.GetFullPath(_dataFolder);
        }

        var normalized = FolderPathResolver.Normalize(relativePath);
        var slash = normalized.IndexOf('/');
        return slash <= 0 ? null : FolderIn(root, normalized[..slash]);
    }

    /// <summary>Whether saves of this document are recorded: it is in a project that has the history switched on.</summary>
    public async Task<bool> IsEnabledAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var project = ProjectFolderOf(relativePath);
        var real = _rootIsProject ? Path.GetFullPath(_rootProvider()) : RealProjectFolderOfPath(relativePath);
        if (project is null || real is null || !Directory.Exists(real))
        {
            return false;
        }

        var info = await ProjectInfoFile.ReadAsync(project, cancellationToken);
        return info?.HistoryEnabled ?? true;
    }

    /// <summary>
    /// Call before a document is overwritten: when its current state on disk is not the newest version (it was changed
    /// outside Sniplake, or has never been recorded), it is kept as an "external" version.
    /// </summary>
    public async Task CaptureCurrentAsync(string relativePath, string fullPath, CancellationToken cancellationToken = default)
    {
        var project = ProjectFolderOf(relativePath);
        if (project is null || !File.Exists(fullPath))
        {
            return;
        }

        Document current;
        try
        {
            current = _serializer.Parse(await File.ReadAllTextAsync(fullPath, Utf8NoBom, cancellationToken), "document");
        }
        catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
        {
            return; // an unreadable document cannot be kept as a version
        }

        if (SafeId(current) is not { } documentId)
        {
            return; // a document without an id gets one on this save; there is nothing to match its old state to
        }

        var newest = await NewestAsync(project, documentId, cancellationToken);
        if (newest is not null && await SameStateAsync(newest, current, cancellationToken))
        {
            return;
        }

        await WriteVersionAsync(project, current, HistoryAuthorKind.External, documentId, cancellationToken);
    }

    /// <summary>Call after a document was saved: records the saved state (merging into the newest version when the rules allow).</summary>
    public async Task RecordAsync(string relativePath, Document saved, CancellationToken cancellationToken = default)
    {
        var project = ProjectFolderOf(relativePath);
        if (project is null || SafeId(saved) is not { } documentId)
        {
            return;
        }

        var newest = await NewestAsync(project, documentId, cancellationToken);
        var now = _timeProvider.GetLocalNow().DateTime;

        var merge = _kind == HistoryAuthorKind.User
                    && !NoMergeScope.Value
                    && newest is { Kind: HistoryAuthorKind.User, Updated: { } at }
                    && string.Equals(newest.Author, saved.UpdatedBy ?? string.Empty, StringComparison.Ordinal)
                    && now - at < MergeWindow;

        // The time is in the name, so a merged version becomes a file with the new time and the old one goes.
        await WriteVersionAsync(project, saved, _kind, documentId, cancellationToken);
        if (merge)
        {
            File.Delete(newest!.FilePath);
        }
        PruneVersions(project, documentId);
    }

    /// <summary>The versions of a document, newest first.</summary>
    public async Task<IReadOnlyList<HistoryVersion>> ListAsync(
        string projectFolder, string documentId, CancellationToken cancellationToken = default)
    {
        var found = new List<HistoryVersion>();
        foreach (var file in VersionFiles(projectFolder, documentId)) // already newest first
        {
            var version = await TryReadVersionAsync(file, documentId, cancellationToken);
            if (version is not null)
            {
                found.Add(version);
            }
        }
        return found;
    }

    /// <summary>The newest version of a document, or null; only that one file is read.</summary>
    private async Task<HistoryVersion?> NewestAsync(string projectFolder, string documentId, CancellationToken cancellationToken)
    {
        foreach (var file in VersionFiles(projectFolder, documentId))
        {
            if (await TryReadVersionAsync(file, documentId, cancellationToken) is { } version)
            {
                return version;
            }
        }
        return null;
    }

    /// <summary>
    /// The files of the versions of a document, newest first, found by their names alone. A document's id is the whole name up
    /// to the last underscore, so a document whose id begins with another's is not mistaken for it.
    /// </summary>
    private static IReadOnlyList<string> VersionFiles(string projectFolder, string documentId)
    {
        var folder = Path.Combine(projectFolder, FolderName);
        if (!Directory.Exists(folder) || documentId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return [];
        }

        return Directory.EnumerateFiles(folder, documentId + "_*" + DocumentFileName.Extension)
            .Where(file => TryParseName(file, out var id, out _) && id == documentId)
            .OrderByDescending(file => Path.GetFileName(file), StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Splits <c>&lt;id&gt;_&lt;time&gt;.md</c> into the document id and the UTC time of the version.</summary>
    private static bool TryParseName(string file, out string documentId, out DateTime utc)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var underscore = name.LastIndexOf('_');
        documentId = underscore > 0 ? name[..underscore] : string.Empty;
        utc = default;
        return underscore > 0
               && DateTime.TryParseExact(name[(underscore + 1)..], TimeFormat, System.Globalization.CultureInfo.InvariantCulture,
                   System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out utc);
    }

    /// <summary>The id of a document as far as it can name a file; null when it has none or it holds characters a name cannot.</summary>
    private static string? SafeId(Document document) =>
        DocumentId.Get(document) is { } id && id.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? id : null;

    /// <summary>The document as it was in a version.</summary>
    public async Task<Document> ReadAsync(HistoryVersion version, CancellationToken cancellationToken = default) =>
        _serializer.Parse(await File.ReadAllTextAsync(version.FilePath, Utf8NoBom, cancellationToken), "document");

    /// <summary>
    /// Puts a version back as the content of the document (the title and place stay). The current state is kept as a version
    /// first when it is not one yet, and the restored state becomes a version of its own, so a restore can be undone.
    /// </summary>
    public async Task RestoreAsync(
        IDocumentRepository repository, string relativePath, HistoryVersion version, CancellationToken cancellationToken = default)
    {
        var current = await repository.LoadAsync(relativePath, cancellationToken)
                      ?? throw new FileNotFoundException("The document no longer exists.", relativePath);
        var old = await ReadAsync(version, cancellationToken);

        current.Content = old.Content;
        current.Tags = [.. old.Tags];
        current.Flagged = old.Flagged;
        var keep = current.Fields.Where(f => f.Key is DocumentId.FieldName).ToList(); // the identity never changes
        current.Fields = new OrderedDictionary<string, object?>();
        foreach (var field in keep)
        {
            current.Fields[field.Key] = field.Value;
        }
        foreach (var field in old.Fields.Where(f => f.Key is not (DocumentId.FieldName or DocumentHeaderKeys.HistoryKind)))
        {
            current.Fields[field.Key] = field.Value;
        }

        using (SuppressMerge())
        {
            await repository.SaveAsync(current, overwriteExternalChanges: false, cancellationToken);
        }
    }

    /// <summary>Deletes every version in a project (used when the history is turned off and the user wants it gone).</summary>
    public static async Task DeleteAllAsync(string projectFolder, CancellationToken cancellationToken = default)
    {
        var folder = Path.Combine(projectFolder, FolderName);
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*" + DocumentFileName.Extension))
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.Delete(file);
        }
        await Task.CompletedTask;
    }

    /// <summary>
    /// How many versions would be lost by moving a document, or every document in a folder, to a folder of another project:
    /// the versions go along only when the target project keeps a history (0 when it does, or when the project stays the same).
    /// </summary>
    /// <param name="oldPath">The document or folder, relative to <c>projects/</c>, before the move.</param>
    /// <param name="targetFolderPath">The folder it goes to, relative to <c>projects/</c>.</param>
    public async Task<int> VersionsLostOnMoveAsync(string oldPath, string targetFolderPath, CancellationToken cancellationToken = default)
    {
        var from = ProjectFolderOfPath(oldPath);
        var to = ProjectFolderOfPath(targetFolderPath);
        if (from is null || to is null || SameFolder(from, to) || await IsHistoryOnAsync(to, cancellationToken))
        {
            return 0;
        }

        var lost = 0;
        foreach (var id in await DocumentIdsAsync(oldPath, cancellationToken))
        {
            lost += VersionFiles(from, id).Count;
        }
        return lost;
    }

    /// <summary>
    /// Call after a document, or a folder with documents, was moved to another project: the versions of each document leave
    /// the history of the old project and go into that of the new one, or are deleted when the new project keeps no history.
    /// Moves within one project change nothing. Returns how many versions were carried over.
    /// </summary>
    /// <param name="oldPath">Where it was, relative to <c>projects/</c>.</param>
    /// <param name="newPath">Where it is now, relative to <c>projects/</c>.</param>
    public async Task<int> TransferAfterMoveAsync(string oldPath, string newPath, CancellationToken cancellationToken = default)
    {
        var from = ProjectFolderOfPath(oldPath);
        var to = ProjectFolderOfPath(newPath);
        if (from is null || to is null || SameFolder(from, to))
        {
            return 0;
        }

        var keep = await IsHistoryOnAsync(to, cancellationToken);
        var carried = 0;
        foreach (var id in await DocumentIdsAsync(newPath, cancellationToken))
        {
            foreach (var file in VersionFiles(from, id))
            {
                if (keep)
                {
                    var folder = Path.Combine(to, FolderName);
                    Directory.CreateDirectory(folder);
                    File.Move(file, Path.Combine(folder, Path.GetFileName(file)), overwrite: false);
                    carried++;
                }
                else
                {
                    File.Delete(file);
                }
            }
        }
        return carried;
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static async Task<bool> IsHistoryOnAsync(string projectFolder, CancellationToken cancellationToken) =>
        (await ProjectInfoFile.ReadAsync(projectFolder, cancellationToken))?.HistoryEnabled ?? true;

    /// <summary>Where the history of a project is kept: the project's folder, or its data folder when it is from elsewhere.</summary>
    private string FolderIn(string root, string project) =>
        _locations is null ? Path.Combine(root, project) : _locations.DataFolderIn(root, project);

    /// <summary>The project folder a path (document or folder, relative to <c>projects/</c>) lies in: its first segment.</summary>
    private string? ProjectFolderOfPath(string path)
    {
        var normalized = FolderPathResolver.Normalize(path);
        if (_rootIsProject || normalized.Length == 0)
        {
            return null;
        }

        var slash = normalized.IndexOf('/');
        return FolderIn(Path.GetFullPath(_rootProvider()), slash < 0 ? normalized : normalized[..slash]);
    }

    /// <summary>The folder of the project a path lies in, where its documents are (not where its history is).</summary>
    private string? RealProjectFolderOfPath(string path)
    {
        var normalized = FolderPathResolver.Normalize(path);
        if (_rootIsProject || normalized.Length == 0)
        {
            return null;
        }

        var slash = normalized.IndexOf('/');
        var name = slash < 0 ? normalized : normalized[..slash];
        var root = Path.GetFullPath(_rootProvider());
        return _locations is null ? Path.Combine(root, name) : _locations.FolderIn(root, name);
    }

    /// <summary>The ids of the document at a path, or of every document in the folder at that path (hidden folders left out).</summary>
    private async Task<IReadOnlyList<string>> DocumentIdsAsync(string path, CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(_rootProvider());
        var full = _locations is null
            ? Path.Combine(root, FolderPathResolver.Normalize(path).Replace('/', Path.DirectorySeparatorChar))
            : _locations.FullPathIn(root, path);
        var hiddenBase = RealProjectFolderOfPath(path) ?? root; // hidden folders are looked for below the project, whichever drive it is on
        IEnumerable<string> files = File.Exists(full)
            ? [full]
            : Directory.Exists(full)
                ? Directory.EnumerateFiles(full, "*" + DocumentFileName.Extension, SearchOption.AllDirectories)
                : [];

        var ids = new List<string>();
        foreach (var file in files)
        {
            if (HiddenPaths.IsHidden(Path.GetRelativePath(hiddenBase, file)))
            {
                continue;
            }

            try
            {
                var document = _serializer.Parse(await File.ReadAllTextAsync(file, Utf8NoBom, cancellationToken), "document");
                if (SafeId(document) is { } id)
                {
                    ids.Add(id);
                }
            }
            catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
            {
                // an unreadable document has no versions to follow
            }
        }
        return ids;
    }

    /// <summary>Deletes the versions of one document (it was deleted for good).</summary>
    public async Task DeleteVersionsOfAsync(string projectFolder, string documentId, CancellationToken cancellationToken = default)
    {
        foreach (var file in VersionFiles(projectFolder, documentId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.Delete(file);
        }
        await Task.CompletedTask;
    }

    /// <summary>The number of versions kept in a project, all documents together.</summary>
    public static int CountVersions(string projectFolder)
    {
        var folder = Path.Combine(projectFolder, FolderName);
        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*" + DocumentFileName.Extension).Count() : 0;
    }

    private async Task<bool> SameStateAsync(HistoryVersion newest, Document current, CancellationToken cancellationToken)
    {
        if (newest.Updated != current.Updated)
        {
            return false;
        }

        var kept = await ReadAsync(newest, cancellationToken);
        return kept.Content == current.Content && kept.Title == current.Title;
    }

    private async Task WriteVersionAsync(
        string projectFolder, Document state, HistoryAuthorKind kind, string documentId, CancellationToken cancellationToken)
    {
        // A round trip gives a copy that can carry the extra field without touching the document being saved.
        var copy = _serializer.Parse(_serializer.Serialize(state), "document");
        copy.Fields[DocumentHeaderKeys.HistoryKind] = kind.ToString().ToLowerInvariant();
        copy.Location = null;

        var folder = Path.Combine(projectFolder, FolderName);
        Directory.CreateDirectory(folder);
        var stamp = _timeProvider.GetUtcNow().UtcDateTime;
        var path = Path.Combine(folder, VersionName(documentId, stamp));
        while (File.Exists(path)) // two versions in the same millisecond: the later one gets the next
        {
            stamp = stamp.AddMilliseconds(1);
            path = Path.Combine(folder, VersionName(documentId, stamp));
        }

        var temp = path + ".tmp";
        await File.WriteAllTextAsync(temp, _serializer.Serialize(copy), Utf8NoBom, cancellationToken);
        File.Move(temp, path, overwrite: true);
    }

    private static string VersionName(string documentId, DateTime utc) =>
        documentId + "_" + utc.ToString(TimeFormat, System.Globalization.CultureInfo.InvariantCulture) + DocumentFileName.Extension;

    /// <summary>Removes what exceeds the limits; works on the names alone. The newest version always stays.</summary>
    private void PruneVersions(string projectFolder, string documentId)
    {
        var files = VersionFiles(projectFolder, documentId);
        var limit = _timeProvider.GetUtcNow().UtcDateTime - MaxAge;
        for (var i = 1; i < files.Count; i++)
        {
            var tooMany = i >= MaxVersions;
            var tooOld = TryParseName(files[i], out _, out var at) && at < limit;
            if (tooMany || tooOld)
            {
                File.Delete(files[i]);
            }
        }
    }

    private async Task<HistoryVersion?> TryReadVersionAsync(string file, string documentId, CancellationToken cancellationToken)
    {
        try
        {
            var document = _serializer.Parse(await File.ReadAllTextAsync(file, Utf8NoBom, cancellationToken), "document");
            var kind = document.Fields.TryGetValue(DocumentHeaderKeys.HistoryKind, out var k)
                       && Enum.TryParse<HistoryAuthorKind>(k?.ToString(), ignoreCase: true, out var parsed)
                ? parsed
                : HistoryAuthorKind.External;
            return new HistoryVersion(
                Path.GetFileNameWithoutExtension(file), documentId, document.Updated, document.UpdatedBy ?? string.Empty, kind, file);
        }
        catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
        {
            return null; // a damaged or locked version file is skipped, not fatal
        }
    }
}
