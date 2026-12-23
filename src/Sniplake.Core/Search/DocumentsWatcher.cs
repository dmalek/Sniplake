using Sniplake.Core.Logging;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Search;

/// <summary>
/// Watches the documents folder and keeps the <see cref="DocumentIndex"/> in sync with changes made outside
/// the app (other editors, file sync). Events are collected for a short time and then applied as one batch.
/// </summary>
public sealed class DocumentsWatcher : IDisposable
{
    private static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(300);

    private readonly RootFolderPaths _paths;
    private readonly DocumentIndex? _index;
    private readonly IAppLogger _logger;
    private readonly TimeSpan _debounce;
    private readonly object _lock = new();
    private readonly HashSet<string> _pendingDocuments = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _processing = new(1, 1);

    private readonly List<FileSystemWatcher> _watchers = [];
    private Timer? _timer;
    private bool _pendingFullReload;
    private bool _disposed;

    public DocumentsWatcher(
        RootFolderPaths paths, DocumentIndex? index, TimeSpan? debounce = null, IAppLogger? logger = null)
    {
        _paths = paths;
        _index = index;
        _logger = logger ?? NullAppLogger.Instance;
        _debounce = debounce ?? DefaultDebounce;
    }

    /// <summary>
    /// Raised (on a timer thread) after a batch of changes was applied: whether everything has to be read again (a folder changed)
    /// and which documents changed (paths relative to the projects folder). Lets a UI follow what other programs did.
    /// </summary>
    public event Action<bool, IReadOnlyList<string>>? ChangesProcessed;

    /// <summary>The folders to watch: <c>projects/</c> and the folders of the projects that are elsewhere (their paths start with the project's name).</summary>
    private List<(string Folder, string Prefix)> WatchedFolders()
    {
        var folders = new List<(string Folder, string Prefix)> { (_paths.Projects, string.Empty) };
        folders.AddRange(_paths.Locations.ExternalNames.Select(name => (_paths.Locations.FolderOf(name), name + "/")));
        return folders.Where(f => Directory.Exists(f.Folder)).ToList();
    }

    /// <summary>Starts watching; does nothing if already started or if none of the watched folders exists.</summary>
    public void Start()
    {
        var folders = WatchedFolders();
        if (_watchers.Count > 0 || folders.Count == 0)
        {
            return;
        }

        _timer = new Timer(_ => _ = ProcessPendingAsync(), null, Timeout.Infinite, Timeout.Infinite);

        foreach (var (folder, prefix) in folders)
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                               | NotifyFilters.Size | NotifyFilters.CreationTime,
                InternalBufferSize = 64 * 1024,
            };
            watcher.Created += (_, e) => OnPathChanged(e.FullPath, folder, prefix);
            watcher.Changed += (_, e) => OnPathChanged(e.FullPath, folder, prefix);
            watcher.Deleted += (_, e) => OnPathChanged(e.FullPath, folder, prefix);
            watcher.Renamed += (_, e) =>
            {
                OnPathChanged(e.OldFullPath, folder, prefix);
                OnPathChanged(e.FullPath, folder, prefix);
            };
            watcher.Error += (_, _) => Schedule(fullReload: true, relativeDocumentPath: null); // events were lost
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
    }

    private void OnPathChanged(string fullPath, string folder, string prefix)
    {
        var relative = prefix + Path.GetRelativePath(folder, fullPath).Replace('\\', '/');

        if (HiddenPaths.IsHidden(relative) || relative.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
        {
            return; // hidden files and our own temporary files
        }

        if (relative.EndsWith(DocumentFileName.Extension, StringComparison.OrdinalIgnoreCase))
        {
            Schedule(fullReload: false, relative);
        }
        else
        {
            // A folder was created, renamed or deleted: its documents are affected, so reload everything.
            Schedule(fullReload: true, relativeDocumentPath: null);
        }
    }

    private void Schedule(bool fullReload, string? relativeDocumentPath)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            if (fullReload)
            {
                _pendingFullReload = true;
            }
            if (relativeDocumentPath is not null)
            {
                _pendingDocuments.Add(relativeDocumentPath);
            }
            _timer?.Change(_debounce, Timeout.InfiniteTimeSpan); // restart: wait until the changes calm down
        }
    }

    private async Task ProcessPendingAsync()
    {
        await _processing.WaitAsync();
        try
        {
            bool fullReload;
            string[] documents;
            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }
                fullReload = _pendingFullReload;
                documents = _pendingDocuments.ToArray();
                _pendingFullReload = false;
                _pendingDocuments.Clear();
            }

            if (_index is not null)
            {
                if (fullReload)
                {
                    await _index.ReloadAsync();
                }
                else
                {
                    foreach (var document in documents)
                    {
                        await _index.RefreshAsync(document);
                    }
                }
            }

            ChangesProcessed?.Invoke(fullReload, documents);
        }
        catch (Exception ex)
        {
            // This runs on a timer thread where an unhandled exception would end the whole app.
            // A failed refresh only leaves the index stale until the next change.
            _logger.Error("Handling a file change failed.", ex);
        }
        finally
        {
            _processing.Release();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
        }
        foreach (var watcher in _watchers)
        {
            watcher.Dispose();
        }

        _watchers.Clear();
        _timer?.Dispose();
        _timer = null;
    }
}
