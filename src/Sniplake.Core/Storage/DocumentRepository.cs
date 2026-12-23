using System.Text;
using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

/// <summary>Reads and writes documents as Markdown files in the folder it is given.</summary>
public sealed class DocumentRepository : IDocumentRepository
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private readonly FolderPathResolver _resolver;
    private readonly DocumentSerializer _serializer;
    private readonly TimeProvider _timeProvider;
    private readonly bool _pathsRelativeToProject;
    private readonly IDocumentAuthor? _author;
    private readonly ProjectHistory? _history;

    /// <param name="author">Whose name is written as creator and last editor of the documents saved here; none leaves them unsigned.</param>
    /// <param name="history">Keeps versions of the documents saved here; none without it.</param>
    /// <param name="pathsRelativeToProject">True when the resolver points at one project (the MCP server), so the paths of its documents start inside it.</param>
    public DocumentRepository(
        FolderPathResolver resolver, DocumentSerializer serializer, TimeProvider? timeProvider = null,
        IDocumentAuthor? author = null, ProjectHistory? history = null, bool pathsRelativeToProject = false)
    {
        _history = history;
        _resolver = resolver;
        _serializer = serializer;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _pathsRelativeToProject = pathsRelativeToProject;
        _author = author;
    }

    public async Task<DocumentLoadResult> LoadAllAsync(CancellationToken cancellationToken = default)
    {
        var documents = new List<Document>();
        var errors = new List<DocumentLoadError>();

        // The root, then the projects that are elsewhere: their documents get the name of the project in front of the path.
        var external = _resolver.ExternalRoots;
        var scans = new List<(string Root, string Prefix)> { (_resolver.Root, string.Empty) };
        scans.AddRange(external.Select(e => (e.Folder, e.Name + "/")));

        foreach (var (root, prefix) in scans)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            var files = Directory.EnumerateFiles(root, "*" + DocumentFileName.Extension, SearchOption.AllDirectories)
                .Order(StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                var relativePath = prefix + Path.GetRelativePath(root, file).Replace('\\', '/');
                if (HiddenPaths.IsHidden(relativePath))
                {
                    continue; // history, recycle bin and other application folders
                }

                if (_resolver.IsInDisabledProject(relativePath))
                {
                    continue; // switched off: nothing of it is loaded
                }

                if (prefix.Length == 0 && external.Any(e => relativePath.StartsWith(e.Name + "/", StringComparison.OrdinalIgnoreCase)))
                {
                    continue; // a folder of the root with the name of a project that is elsewhere: that project wins
                }

                try
                {
                    documents.Add(await ReadAsync(file, relativePath, cancellationToken));
                }
                catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
                {
                    errors.Add(new DocumentLoadError(relativePath, ex.Message));
                }
            }
        }

        return new DocumentLoadResult(documents, errors);
    }

    public async Task<Document?> LoadAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var fullPath = _resolver.ResolveFile(relativePath);
        return File.Exists(fullPath)
            ? await ReadAsync(fullPath, FolderPathResolver.Normalize(relativePath), cancellationToken)
            : null;
    }

    public async Task SaveAsync(
        Document document, bool overwriteExternalChanges = false, CancellationToken cancellationToken = default)
    {
        if (_pathsRelativeToProject)
        {
            // The document goes into the index as it is (the server does not read it back), so it must carry what a loaded one does.
            document.PathsRelativeToProject = true;
        }

        var folder = _resolver.ResolveFolder(document.FolderPath);
        Directory.CreateDirectory(folder);

        var now = _timeProvider.GetLocalNow().DateTime;
        document.Created ??= now;
        document.Updated = now;
        DocumentSignature.Apply(document, _author, isNew: document.FileName is null);
        DocumentId.Ensure(document);

        document.FileName ??= FindFreeFileName(folder, DocumentFileName.Slugify(document.Title), currentName: null);
        document.Location = null; // only a document in the recycle bin carries its old place
        var fullPath = Path.Combine(folder, document.FileName);

        if (!overwriteExternalChanges
            && document.FileLastWriteUtc is { } loadedAt
            && File.Exists(fullPath)
            && File.GetLastWriteTimeUtc(fullPath) != loadedAt)
        {
            throw new DocumentConflictException(document.RelativePath!);
        }

        var recordHistory = _history is not null && await _history.IsEnabledAsync(document.RelativePath!, cancellationToken);
        if (recordHistory)
        {
            await _history!.CaptureCurrentAsync(document.RelativePath!, fullPath, cancellationToken);
        }

        // Write to a temp file first so a crash cannot leave a half-written document.
        var tempPath = fullPath + ".tmp";
        await File.WriteAllTextAsync(tempPath, _serializer.Serialize(document), Utf8NoBom, cancellationToken);
        File.Move(tempPath, fullPath, overwrite: true);
        document.FileLastWriteUtc = File.GetLastWriteTimeUtc(fullPath);
        document.FileCreatedUtc = File.GetCreationTimeUtc(fullPath);

        if (recordHistory)
        {
            await _history!.RecordAsync(document.RelativePath!, document, cancellationToken);
        }
    }

    public Task DeleteAsync(Document document, CancellationToken cancellationToken = default)
    {
        if (document.RelativePath is { } relativePath)
        {
            File.Delete(_resolver.ResolveFile(relativePath));
        }
        return Task.CompletedTask;
    }

    public Task MoveAsync(Document document, string newFolderPath, CancellationToken cancellationToken = default)
    {
        var oldRelativePath = document.RelativePath
                              ?? throw new ArgumentException("The document has not been saved yet.", nameof(document));
        var source = _resolver.ResolveFile(oldRelativePath);
        var targetFolder = _resolver.ResolveFolder(newFolderPath);

        if (string.Equals(Path.GetDirectoryName(source), targetFolder, StringComparison.OrdinalIgnoreCase))
        {
            return Task.CompletedTask; // already there
        }

        Directory.CreateDirectory(targetFolder);
        var fileName = FindFreeFileName(targetFolder, Path.GetFileNameWithoutExtension(source), currentName: null);
        File.Move(source, Path.Combine(targetFolder, fileName)); // content and file time stay as they are

        document.FolderPath = FolderPathResolver.Normalize(newFolderPath);
        document.FileName = fileName;
        return Task.CompletedTask;
    }


    public async Task RenameAsync(Document document, string newTitle, CancellationToken cancellationToken = default)
    {
        var oldRelativePath = document.RelativePath
                              ?? throw new ArgumentException("The document has not been saved yet.", nameof(document));
        var oldPath = _resolver.ResolveFile(oldRelativePath);

        // The file is rewritten with the new title, so changes made by someone else must not be lost.
        if (document.FileLastWriteUtc is { } loadedAt && File.Exists(oldPath) && File.GetLastWriteTimeUtc(oldPath) != loadedAt)
        {
            throw new DocumentConflictException(oldRelativePath);
        }

        document.Title = newTitle.Trim();
        var now = _timeProvider.GetLocalNow().DateTime;
        document.Created ??= now;
        document.Updated = now;
        DocumentSignature.Apply(document, _author, isNew: false);
        DocumentId.Ensure(document);

        var folder = Path.GetDirectoryName(oldPath)!;
        var newName = FindFreeFileName(folder, DocumentFileName.Slugify(document.Title), currentName: document.FileName);
        var newPath = Path.Combine(folder, newName);
        document.Location = null;

        var recordHistory = _history is not null && await _history.IsEnabledAsync(oldRelativePath, cancellationToken);
        if (recordHistory)
        {
            await _history!.CaptureCurrentAsync(oldRelativePath, oldPath, cancellationToken);
        }

        var tempPath = newPath + ".tmp";
        await File.WriteAllTextAsync(tempPath, _serializer.Serialize(document), Utf8NoBom, cancellationToken);
        File.Move(tempPath, newPath, overwrite: true);

        if (!newName.Equals(document.FileName, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(oldPath);
        }
        document.FileName = newName;
        document.FileLastWriteUtc = File.GetLastWriteTimeUtc(newPath);
        document.FileCreatedUtc = File.GetCreationTimeUtc(newPath);

        if (recordHistory)
        {
            await _history!.RecordAsync(document.RelativePath!, document, cancellationToken);
        }
    }

    private async Task<Document> ReadAsync(string fullPath, string relativePath, CancellationToken cancellationToken)
    {
        var lastWriteUtc = File.GetLastWriteTimeUtc(fullPath); // taken before reading: a change during the read counts as a conflict later
        // Share read/write/delete so that reading a document never blocks an editor or sync tool working on the same file.
        await using var stream = new FileStream(
            fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 4096, useAsync: true);
        using var reader = new StreamReader(stream, Utf8NoBom, detectEncodingFromByteOrderMarks: true);
        var text = await reader.ReadToEndAsync(cancellationToken);
        var document = _serializer.Parse(text, Path.GetFileNameWithoutExtension(fullPath));

        var slash = relativePath.LastIndexOf('/');
        document.FolderPath = slash < 0 ? string.Empty : relativePath[..slash];
        document.FileName = relativePath[(slash + 1)..];
        document.FileLastWriteUtc = lastWriteUtc;
        document.FileCreatedUtc = File.GetCreationTimeUtc(fullPath);
        document.PathsRelativeToProject = _pathsRelativeToProject;
        return document;
    }

    /// <summary>
    /// A file name based on <paramref name="stem"/> that is not taken in the folder ("name.md", "name-2.md"...).
    /// The document's own <paramref name="currentName"/> counts as free.
    /// </summary>
    private static string FindFreeFileName(string folder, string stem, string? currentName)
    {
        for (var number = 1; ; number++)
        {
            var name = (number == 1 ? stem : $"{stem}-{number}") + DocumentFileName.Extension;
            if (name.Equals(currentName, StringComparison.OrdinalIgnoreCase) || !File.Exists(Path.Combine(folder, name)))
            {
                return name;
            }
        }
    }
}
