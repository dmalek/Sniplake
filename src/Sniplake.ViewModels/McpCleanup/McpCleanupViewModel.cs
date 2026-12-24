using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Maintenance;
using Sniplake.ViewModels.Dialogs;

namespace Sniplake.ViewModels.McpCleanup;

/// <summary>
/// Tools: tidies what the MCP server leaves next to settings.json, the copies of documents made before their text was replaced
/// (<c>mcp-backups</c>) and the request log. Only file names and sizes are looked at, never any text.
/// </summary>
public sealed partial class McpCleanupViewModel : ObservableObject
{
    private readonly WorkspaceContext _workspace;
    private readonly IDialogService _dialogs;
    private IReadOnlyList<string> _found = [];
    private int _refresh;

    public McpCleanupViewModel(WorkspaceContext workspace, IDialogService dialogs)
    {
        _workspace = workspace;
        _dialogs = dialogs;
        _backupsText = string.Empty;
        _logText = string.Empty;
        _ = RefreshAsync();
    }

    public string Title { get; } = Loc.T("mcpCleanup.title");

    public string Description { get; } = Loc.T("mcpCleanup.desc");

    public string DaysLabel { get; } = Loc.T("mcpCleanup.days");

    public string BackupsHeader { get; } = Loc.T("mcpCleanup.backups");

    public string LogHeader { get; } = Loc.T("mcpCleanup.log");

    public string DeleteBackupsLabel { get; } = Loc.T("mcpCleanup.deleteBackups");

    public string ClearLogLabel { get; } = Loc.T("mcpCleanup.clearLog");

    public string CloseLabel { get; } = Loc.T("common.close");

    /// <summary>Copies at least this many days old are offered for deletion (never negative).</summary>
    public decimal? Days
    {
        get => _days;
        set
        {
            var days = Math.Clamp((int)(value ?? 0), 0, 3650);
            if (SetProperty(ref _days, days))
            {
                _ = RefreshAsync();
            }
        }
    }

    private decimal? _days = McpHousekeeping.DefaultBackupDays;

    [ObservableProperty]
    private string _backupsText;

    [ObservableProperty]
    private string _logText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteBackupsCommand))]
    private bool _hasBackups;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearLogCommand))]
    private bool _hasLog;

    /// <summary>Path of settings.json of the open workspace, or null while none is open.</summary>
    private string? SettingsPath => _workspace.Current?.SettingsService?.FilePath;

    /// <summary>Looks at the folder and the log again.</summary>
    public async Task RefreshAsync()
    {
        var path = SettingsPath;
        var days = (int)(_days ?? 0);
        var token = Interlocked.Increment(ref _refresh);
        var found = path is null ? null : await Task.Run(() => McpHousekeeping.Find(path, days, DateTime.Now));
        if (token != _refresh)
        {
            return; // a newer look is on its way
        }

        _found = found?.BackupFiles ?? [];
        HasBackups = _found.Count > 0;
        HasLog = found?.LogBytes > 0;
        BackupsText = _found.Count == 0
            ? Loc.F("mcpCleanup.noBackups", days)
            : Loc.F("mcpCleanup.backupsFound", _found.Count, FormatSize(found!.BackupBytes), days);
        LogText = HasLog ? Loc.F("mcpCleanup.logSize", FormatSize(found!.LogBytes)) : Loc.T("mcpCleanup.noLog");
    }

    [RelayCommand(CanExecute = nameof(HasBackups))]
    private async Task DeleteBackupsAsync()
    {
        if (SettingsPath is not { } path || _found.Count == 0)
        {
            return;
        }

        var files = _found;
        if (!await _dialogs.ConfirmAsync(Title, Loc.F("mcpCleanup.deleteConfirm", files.Count)))
        {
            return;
        }

        await Task.Run(() => McpHousekeeping.DeleteBackups(path, files));
        await RefreshAsync();
    }

    [RelayCommand(CanExecute = nameof(HasLog))]
    private async Task ClearLogAsync()
    {
        if (SettingsPath is not { } path || !await _dialogs.ConfirmAsync(Title, Loc.T("mcpLog.clearConfirm")))
        {
            return;
        }

        await Task.Run(() => McpHousekeeping.ClearLog(path));
        await RefreshAsync();
    }

    internal static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / (1024.0 * 1024.0):0.#} MB",
    };
}
