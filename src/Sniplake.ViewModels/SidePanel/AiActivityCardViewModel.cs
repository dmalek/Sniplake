using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Settings;

namespace Sniplake.ViewModels.SidePanel;

/// <summary>An assistant that called lately; <paramref name="State"/> is "active" or "idle".</summary>
public sealed record AiClientRow(string Name, string State, bool Active);

/// <summary>One thing the assistants may or may not do: ✓ or ✕ and what.</summary>
public sealed record AiPermissionRow(bool Allowed, string Text)
{
    public string Mark => Allowed ? "✓" : "✕";
}

/// <summary>One recent request: time, what it did, whether it was answered (or why not) and the details for the tooltip.</summary>
public sealed record AiRequestRow(string Time, string Text, string Result, bool Failed, string Details);

/// <summary>
/// What the AI assistants (through the MCP server) may do in the open workspace and what they asked for lately: the applications that
/// called, what they see, the permissions and the newest requests, as in the AI access card of the Windows app. It reads
/// <c>mcp-requests.log</c> next to settings.json, which never holds document text, and reads it again while the card is shown.
/// </summary>
public sealed partial class AiActivityCardViewModel : SideCardViewModel, IDisposable
{
    private static readonly TimeSpan ClientWindow = TimeSpan.FromHours(24);
    private static readonly TimeSpan ActiveWithin = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(3);
    private const int MaxRows = 30;

    private readonly WorkspaceContext _workspace;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly CancellationTokenSource _stop = new();
    private int _refresh;
    private readonly Action? _showLog;

    public AiActivityCardViewModel(WorkspaceContext workspace, Action? showLog = null)
        : base("ai", Loc.T("main.sideAi"), "sparkle")
    {
        _workspace = workspace;
        _showLog = showLog;
        _workspace.Changed += (_, _) => _ = RefreshAsync();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsActive) && IsActive)
            {
                _ = RefreshAsync();
            }
        };
        _ = PollAsync();
        _ = RefreshAsync();
    }

    public ObservableCollection<AiClientRow> Clients { get; } = [];

    public ObservableCollection<AiPermissionRow> Permissions { get; } = [];

    public ObservableCollection<AiRequestRow> Requests { get; } = [];

    public string ClientsTitle { get; } = Loc.T("aiPanel.clients");

    public string NoClientsText { get; } = Loc.T("aiPanel.noClients");

    public string SeesTitle { get; } = Loc.T("aiPanel.sees");

    public string PermissionsTitle { get; } = Loc.T("aiPanel.permissions");

    public string RecentTitle { get; } = Loc.T("aiPanel.recent");

    public string NoRequestsText { get; } = Loc.T("aiPanel.noRequests");

    public string ShowLogLabel { get; } = Loc.T("mcp.logButton");

    /// <summary>Opens the request log in a window of its own, which can stay open while the person works.</summary>
    [RelayCommand]
    private void ShowLog() => _showLog?.Invoke();

    public string FootText { get; } = Loc.T("aiPanel.foot");

    public string OffText { get; } = Loc.T("aiPanel.statusOff");

    public bool IsOff { get; private set; }

    public string FocusText { get; private set; } = Loc.T("aiPanel.noFocus");

    public string FocusNote { get; private set; } = string.Empty;

    public bool HasFocusNote => FocusNote.Length > 0;

    public bool HasClients => Clients.Count > 0;

    public bool HasNoRequests => Requests.Count == 0;

    /// <summary>Reads the log and the access settings again.</summary>
    public async Task RefreshAsync()
    {
        var token = Interlocked.Increment(ref _refresh);
        var session = _workspace.Current;
        if (session is null)
        {
            return;
        }

        var access = McpAccessInfo.From(session.Settings);
        var path = session.SettingsService?.FilePath;
        var entries = path is null
            ? []
            : await Task.Run(() => McpActivity.ForWorkspace(McpRequestLog.Read(McpRequestLog.PathFor(path)), access.Workspace));
        if (token != _refresh)
        {
            return;
        }

        Post(() => Apply(access, entries));
    }

    private async Task PollAsync()
    {
        using var timer = new PeriodicTimer(RefreshEvery);
        try
        {
            while (await timer.WaitForNextTickAsync(_stop.Token))
            {
                if (IsActive)
                {
                    await RefreshAsync();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The card is gone.
        }
    }

    private void Post(Action action)
    {
        if (_context is null)
        {
            action();
        }
        else
        {
            _context.Post(_ => action(), null);
        }
    }

    private void Apply(McpAccessInfo access, IReadOnlyList<McpRequestEntry> entries)
    {
        IsOff = !access.Enabled;

        Clients.Clear();
        foreach (var client in McpActivity.Clients(entries, DateTimeOffset.Now, ClientWindow, ActiveWithin))
        {
            Clients.Add(new AiClientRow(client.Name, Loc.T(client.Active ? "aiPanel.active" : "aiPanel.idle"), client.Active));
        }

        var focus = access.FocusText;
        var focused = focus.Length > 0;
        FocusText = focused ? focus : Loc.T("aiPanel.noFocus");
        FocusNote = focused ? Loc.T("aiPanel.focusLocked") : string.Empty;

        Permissions.Clear();
        Permissions.Add(new AiPermissionRow(access.Enabled, Loc.T(focused ? "aiPanel.permReadScope" : "aiPanel.permRead")));
        Permissions.Add(new AiPermissionRow(access.Enabled && access.AllowCreate, Loc.T(focused ? "aiPanel.permCreateProject" : "aiPanel.permCreate")));
        Permissions.Add(new AiPermissionRow(access.Enabled && access.AllowEdit, Loc.F("aiPanel.permUpdate", access.Tag)));

        Requests.Clear();
        foreach (var entry in entries.Take(MaxRows))
        {
            var answered = Loc.T("aiPanel.answered");
            var tool = entry.Arguments.Length > 0 ? $"{entry.Tool}\n{entry.Arguments}" : entry.Tool;
            var client = entry.Client.Length > 0 ? entry.Client + "\n" : string.Empty;
            Requests.Add(new AiRequestRow(
                entry.Time.LocalDateTime.ToString("HH:mm"), McpActionDescription.Text(entry),
                entry.Success ? answered : entry.Message, !entry.Success,
                $"{client}{entry.Time.LocalDateTime:g}\n{tool}"));
        }

        OnPropertyChanged(nameof(IsOff));
        OnPropertyChanged(nameof(FocusText));
        OnPropertyChanged(nameof(FocusNote));
        OnPropertyChanged(nameof(HasFocusNote));
        OnPropertyChanged(nameof(HasClients));
        OnPropertyChanged(nameof(HasNoRequests));
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
