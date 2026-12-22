using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Settings;
using Sniplake.ViewModels.Dialogs;

namespace Sniplake.ViewModels.McpLog;

/// <summary>One request of an AI assistant as a line of the log.</summary>
public sealed record McpLogRow(string Time, string Description, string Tool, string Client, string Workspace, string Arguments, string Result, bool Failed)
{
    /// <summary>Everything of the request for the tooltip, as the columns may cut it short.</summary>
    public string Details => string.Join('\n', new[] { Time, Description, Tool, Client, Workspace, Arguments, Result }.Where(part => part.Length > 0));
}

/// <summary>
/// The request log of the AI assistants (<c>mcp-requests.log</c> next to settings.json, never any document text), newest first. One
/// view model serves both places it is shown: the window of its own, which stays open while the person works, and the page of the
/// main window. It follows the file while it is active, so new requests appear by themselves.
/// </summary>
public sealed partial class McpLogViewModel : ObservableObject, IDisposable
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

    /// <param name="moveHost">What the host button does: the window moves the log into the main window and the page into a window.</param>
    /// <param name="moveHostLabel">The text of that button.</param>
    public McpLogViewModel(WorkspaceContext workspace, IDialogService dialogs, Action moveHost, string moveHostLabel)
    {
        _workspace = workspace;
        _dialogs = dialogs;
        _moveHost = moveHost;
        MoveHostLabel = moveHostLabel;
        _workspace.Changed += (_, _) => _ = RefreshAsync(force: true);
        _ = PollAsync();
    }

    public string Title { get; } = Loc.T("mcpLog.title");

    public string Description { get; } = Loc.T("mcpLog.desc");

    public string TimeHeader { get; } = Loc.T("mcpLog.time");

    public string ActionHeader { get; } = Loc.T("mcpLog.description");

    public string ToolHeader { get; } = Loc.T("mcpLog.tool");

    public string ClientHeader { get; } = Loc.T("mcpLog.client");

    public string WorkspaceHeader { get; } = Loc.T("mcpLog.workspace");

    public string ArgumentsHeader { get; } = Loc.T("mcpLog.arguments");

    public string ResultHeader { get; } = Loc.T("mcpLog.result");

    public string EmptyText { get; } = Loc.T("mcpLog.empty");

    public string ClearLabel { get; } = Loc.T("mcpLog.clear");

    public string MoveHostLabel { get; }

    public ObservableCollection<McpLogRow> Rows { get; } = [];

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
    private string? LogPath => _workspace.Current?.SettingsService?.FilePath is { } settings ? McpRequestLog.PathFor(settings) : null;

    /// <summary>Reads the log again; without <paramref name="force"/> only when the file has changed since the last read.</summary>
    public async Task RefreshAsync(bool force = false)
    {
        var path = LogPath;
        var token = Interlocked.Increment(ref _refresh);
        var (write, length, entries) = await Task.Run(() =>
        {
            var info = path is null ? null : new FileInfo(path);
            var write = info is { Exists: true } ? info.LastWriteTimeUtc : DateTime.MinValue;
            var length = info is { Exists: true } ? info.Length : -1;
            if (!force && write == _lastWrite && length == _lastLength)
            {
                return (write, length, (IReadOnlyList<McpRequestEntry>?)null);
            }

            return (write, length, path is null ? [] : McpRequestLog.Read(path));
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
                Rows.Add(new McpLogRow(
                    entry.Time.LocalDateTime.ToString("g"), McpActionDescription.Text(entry), entry.Tool, entry.Client, entry.Workspace,
                    entry.Arguments, entry.Success ? Loc.T("mcpLog.ok") : $"{Loc.T("mcpLog.failed")}: {entry.Message}", !entry.Success));
            }

            OnPropertyChanged(nameof(IsEmpty));
        });
    }

    [RelayCommand]
    private async Task ClearAsync()
    {
        if (LogPath is not { } path || !await _dialogs.ConfirmAsync(Title, Loc.T("mcpLog.clearConfirm")))
        {
            return;
        }

        await Task.Run(() => McpRequestLog.Clear(path));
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
