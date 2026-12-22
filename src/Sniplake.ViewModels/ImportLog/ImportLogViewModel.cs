using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Import;
using Sniplake.Core.Localization;
using Sniplake.ViewModels.Dialogs;

namespace Sniplake.ViewModels.ImportLog;

/// <summary>One imported (or refused) file as a line of the log.</summary>
public sealed record ImportLogRow(string Time, string Initiator, string Source, string Size, string Item, string Result, bool Failed)
{
    /// <summary>Everything of the import for the tooltip, as the columns may cut it short.</summary>
    public string Details => string.Join('\n', new[] { Time, Initiator, Source, Size, Item, Result }.Where(part => part.Length > 0));
}

/// <summary>One choice of the filter by who started the import; <see cref="Initiator"/> null means everyone.</summary>
public sealed record ImportLogFilter(string Label, ImportInitiator? Initiator);

/// <summary>
/// The import log (<c>import.log</c> next to settings.json, never any document text), newest first, optionally of one initiator.
/// One view model serves both places it is shown: the window of its own, which stays open while the person works, and the page of
/// the main window. It follows the file while it is active, so new imports appear by themselves.
/// </summary>
public sealed partial class ImportLogViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(2);

    private readonly WorkspaceContext _workspace;
    private readonly IDialogService _dialogs;
    private readonly Action _moveHost;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly CancellationTokenSource _stop = new();
    private DateTime _lastWrite = DateTime.MinValue;
    private long _lastLength = -1;
    private int _refresh;
    private ImportLogFilter _selectedFilter;

    /// <param name="moveHost">What the host button does: the window moves the log into the main window and the page into a window.</param>
    /// <param name="moveHostLabel">The text of that button.</param>
    public ImportLogViewModel(WorkspaceContext workspace, IDialogService dialogs, Action moveHost, string moveHostLabel)
    {
        _workspace = workspace;
        _dialogs = dialogs;
        _moveHost = moveHost;
        MoveHostLabel = moveHostLabel;
        Filters =
        [
            new ImportLogFilter(Loc.T("importLog.all"), null),
            new ImportLogFilter(Loc.T("importLog.app"), ImportInitiator.App),
            new ImportLogFilter(Loc.T("importLog.mcp"), ImportInitiator.Mcp),
        ];
        _selectedFilter = Filters[0];
        _workspace.Changed += (_, _) => _ = RefreshAsync(force: true);
        _ = PollAsync();
    }

    public string Title { get; } = Loc.T("importLog.title");

    public string Description { get; } = Loc.T("importLog.desc");

    public string FilterLabel { get; } = Loc.T("importLog.filter");

    public string TimeHeader { get; } = Loc.T("importLog.time");

    public string InitiatorHeader { get; } = Loc.T("importLog.initiator");

    public string SourceHeader { get; } = Loc.T("importLog.source");

    public string SizeHeader { get; } = Loc.T("importLog.size");

    public string ItemHeader { get; } = Loc.T("importLog.item");

    public string ResultHeader { get; } = Loc.T("importLog.result");

    public string EmptyText { get; } = Loc.T("importLog.empty");

    public string ClearLabel { get; } = Loc.T("importLog.clear");

    public string MoveHostLabel { get; }

    public IReadOnlyList<ImportLogFilter> Filters { get; }

    public ImportLogFilter SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (value is not null && SetProperty(ref _selectedFilter, value))
            {
                _ = RefreshAsync(force: true);
            }
        }
    }

    public ObservableCollection<ImportLogRow> Rows { get; } = [];

    public bool IsEmpty => Rows.Count == 0;

    /// <summary>Whether the log is on screen; the file is only followed while it is.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (SetProperty(ref _isActive, value) && value)
            {
                _ = RefreshAsync(force: true);
            }
        }
    }

    private bool _isActive;

    /// <summary>Path of the log file, or null while no workspace is open.</summary>
    private string? LogPath => _workspace.Current?.SettingsService?.FilePath is { } settings ? FileImportLog.PathFor(settings) : null;

    /// <summary>Reads the log again; without <paramref name="force"/> only when the file has changed since the last read.</summary>
    public async Task RefreshAsync(bool force = false)
    {
        var path = LogPath;
        var initiator = _selectedFilter.Initiator;
        var token = Interlocked.Increment(ref _refresh);
        var (write, length, entries) = await Task.Run(() =>
        {
            var info = path is null ? null : new FileInfo(path);
            var write = info is { Exists: true } ? info.LastWriteTimeUtc : DateTime.MinValue;
            var length = info is { Exists: true } ? info.Length : -1;
            if (!force && write == _lastWrite && length == _lastLength)
            {
                return (write, length, (IReadOnlyList<ImportLogEntry>?)null);
            }

            return (write, length, path is null ? [] : FileImportLog.Read(path, initiator));
        });
        if (entries is null || token != _refresh)
        {
            return;
        }

        Post(() =>
        {
            _lastWrite = write;
            _lastLength = length;
            Rows.Clear();
            foreach (var entry in entries)
            {
                Rows.Add(new ImportLogRow(
                    entry.Time.LocalDateTime.ToString("g"),
                    Loc.T(entry.Initiator == ImportInitiator.Mcp ? "importLog.mcp" : "importLog.app"),
                    entry.Source,
                    entry.Bytes > 0 ? $"{Math.Max(1, entry.Bytes / 1024)} KB" : string.Empty,
                    entry.Item,
                    entry.Error.Length > 0 ? entry.Error : Loc.T("importLog.ok"),
                    entry.Error.Length > 0));
            }

            OnPropertyChanged(nameof(IsEmpty));
        });
    }

    [RelayCommand]
    private async Task ClearAsync()
    {
        if (LogPath is not { } path || !await _dialogs.ConfirmAsync(Title, Loc.T("importLog.clearConfirm")))
        {
            return;
        }

        await Task.Run(() => FileImportLog.Clear(path));
        await RefreshAsync(force: true);
    }

    [RelayCommand]
    private void MoveHost() => _moveHost();

    private async Task PollAsync()
    {
        using var timer = new PeriodicTimer(PollEvery);
        try
        {
            while (await timer.WaitForNextTickAsync(_stop.Token))
            {
                if (_isActive)
                {
                    await RefreshAsync();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The log is closed.
        }
    }

    private void Post(Action action)
    {
        if (_ui is null || SynchronizationContext.Current == _ui)
        {
            action();
        }
        else
        {
            _ui.Post(_ => action(), null);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
