using Sniplake.Core.Logging;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Search;

/// <summary>
/// All available documents in memory for fast searching. Safe to use from several threads
/// (e.g. file watcher callbacks); <see cref="Changed"/> is raised on the calling thread.
/// </summary>
public sealed class DocumentIndex
{
    private readonly IDocumentRepository _repository;
    private readonly IAppLogger _logger;
    private readonly object _lock = new();
    private readonly Dictionary<string, IndexedDocument> _byKey = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<DocumentLoadError> _errors = [];

    public DocumentIndex(IDocumentRepository repository, IAppLogger? logger = null)
    {
        _repository = repository;
        _logger = logger ?? NullAppLogger.Instance;
    }

    public event EventHandler? Changed;

    /// <summary>All indexed documents.</summary>
    public IReadOnlyList<IndexedDocument> Documents
    {
        get
        {
            lock (_lock)
            {
                return _byKey.Values.ToArray();
            }
        }
    }

    /// <summary>Documents that could not be read during the last full load.</summary>
    public IReadOnlyList<DocumentLoadError> Errors
    {
        get
        {
            lock (_lock)
            {
                return _errors;
            }
        }
    }

    /// <summary>
    /// Whether another document (a different file) has the same id as <paramref name="document"/>: the file was copied outside
    /// the app, so the two are no longer one document and one of them has to get a new id.
    /// </summary>
    public bool IsIdUsedByAnother(Document document)
    {
        if (DocumentId.Get(document) is not { } id)
        {
            return false;
        }

        lock (_lock)
        {
            return _byKey.Values.Any(other =>
                DocumentId.Get(other.Document) == id
                && !string.Equals(other.Document.RelativePath, document.RelativePath, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Replaces the whole index with the documents currently on disk .</summary>
    public async Task ReloadAsync(CancellationToken cancellationToken = default)
    {
        var result = await _repository.LoadAllAsync(cancellationToken);

        lock (_lock)
        {
            _byKey.Clear();
            foreach (var document in result.Documents)
            {
                _byKey[document.IndexKey!] = IndexedDocument.Create(document);
            }
            _errors = result.Errors;
            LogSkipped(result.Errors);

        }
        RaiseChanged();
    }

    /// <summary>Re-reads one document from disk: adds or updates it, or removes it if the file is gone or invalid.</summary>
    public async Task RefreshAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var repository = _repository;
        Document? document = null;
        DocumentLoadError? error = null;
        var errorPath = relativePath;
        try
        {
            document = await repository.LoadAsync(relativePath, cancellationToken);
        }
        catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
        {
            error = new DocumentLoadError(errorPath, ex.Message);
            LogSkipped([error]);
        }

        lock (_lock)
        {
            var path = FolderPathResolver.Normalize(relativePath);
            var key = path;
            var errorKey = path;

            IReadOnlyList<DocumentLoadError> Without(IReadOnlyList<DocumentLoadError> list) =>
                list.Where(e => !e.RelativePath.Equals(errorKey, StringComparison.OrdinalIgnoreCase)).ToList();

            _errors = Without(_errors);

            if (document is not null)
            {
                _byKey[key] = IndexedDocument.Create(document);
            }
            else
            {
                _byKey.Remove(key);
                if (error is not null)
                {
                    _errors = [.. _errors, error];
                }
            }
        }
        RaiseChanged();
    }

    /// <summary>Adds or updates a document that was just saved by the app (it must have a path).</summary>
    public void Update(Document document)
    {
        if (document.IndexKey is not { } key)
        {
            throw new ArgumentException("The document has not been saved yet.", nameof(document));
        }

        lock (_lock)
        {
            _byKey[key] = IndexedDocument.Create(document);
        }
        RaiseChanged();
    }

    /// <summary>Removes a document (or everything under a folder when <paramref name="isFolder"/> is true).</summary>
    public void Remove(string relativePath, bool isFolder = false)
    {
        var key = FolderPathResolver.Normalize(relativePath);
        bool removed;

        lock (_lock)
        {
            if (isFolder)
            {
                var prefix = key + "/";
                var keys = _byKey.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
                keys.ForEach(k => _byKey.Remove(k));
                removed = keys.Count > 0;
            }
            else
            {
                removed = _byKey.Remove(key);
            }
        }

        if (removed)
        {
            RaiseChanged();
        }
    }

    /// <summary>Removes a document, as it was indexed.</summary>
    public void Remove(Document document)
    {
        if (document.IndexKey is not { } key)
        {
            return;
        }

        bool removed;
        lock (_lock)
        {
            removed = _byKey.Remove(key);
        }

        if (removed)
        {
            RaiseChanged();
        }
    }

    private void LogSkipped(IEnumerable<DocumentLoadError> errors)
    {
        foreach (var error in errors)
        {
            _logger.Warning($"Document skipped (unreadable): {error.RelativePath}: {error.Message}");
        }
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
