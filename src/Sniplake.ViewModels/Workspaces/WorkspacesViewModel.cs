using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;

namespace Sniplake.ViewModels.Workspaces;

/// <summary>One line of the list of workspaces.</summary>
public sealed record WorkspaceRow(Workspace Workspace, bool IsActive)
{
    public string Name => Workspace.Name;

    public string Path => Workspace.Path;

    public string ActiveLabel => IsActive ? Loc.T("workspaces.active") : string.Empty;

    public string McpLabel => Workspace.McpEnabled ? "AI" : string.Empty;
}

/// <summary>Lists the workspaces; adds, opens, edits and removes them and switches to one, like the Windows app.</summary>
public sealed partial class WorkspacesViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly WorkspaceSwitcher _switcher;
    private readonly IDialogService _dialogs;
    private AppSettings _settings = new();

    public WorkspacesViewModel(ISettingsService settingsService, WorkspaceSwitcher switcher, IDialogService dialogs)
    {
        _settingsService = settingsService;
        _switcher = switcher;
        _dialogs = dialogs;
    }

    public string Title { get; } = Loc.T("workspaces.title");

    public string Description { get; } = Loc.T("workspaces.desc");

    public string McpTip { get; } = Loc.T("mcp.badgeTip");

    public string AddLabel { get; } = Loc.T("workspaces.add");

    public string OpenExistingLabel { get; } = Loc.T("workspaces.openExisting");

    public string EditLabel { get; } = Loc.T("common.edit");

    public string RemoveLabel { get; } = Loc.T("workspaces.remove");

    public string SwitchLabel { get; } = Loc.T("workspaces.switch");

    public string CloseLabel { get; } = Loc.T("common.cancel");

    public ObservableCollection<WorkspaceRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit), nameof(CanRemove), nameof(CanSwitch))]
    [NotifyCanExecuteChangedFor(nameof(EditCommand), nameof(RemoveCommand), nameof(SwitchCommand))]
    private WorkspaceRow? _selectedRow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = string.Empty;

    public bool HasError => Error.Length > 0;

    /// <summary>Raised when the dialog has done its job (the other workspace is loaded) and should close.</summary>
    public event EventHandler? CloseRequested;

    public bool CanEdit => SelectedRow is not null;

    public bool CanRemove => SelectedRow is { IsActive: false } && _settings.Workspaces.Count > 1;

    public bool CanSwitch => SelectedRow is { IsActive: false };

    /// <summary>Loads the workspaces from the settings; call before showing the dialog.</summary>
    public async Task LoadAsync()
    {
        _settings = await _settingsService.LoadAsync();
        WorkspaceCatalog.Normalize(_settings);
        Refresh(WorkspaceCatalog.GetActive(_settings));
    }

    private void Refresh(Workspace? select)
    {
        var active = WorkspaceCatalog.GetActive(_settings);
        Rows.Clear();
        foreach (var workspace in _settings.Workspaces)
        {
            Rows.Add(new WorkspaceRow(workspace, ReferenceEquals(workspace, active)));
        }

        SelectedRow = Rows.FirstOrDefault(row => row.Workspace == select);
        OnPropertyChanged(nameof(CanRemove));
        RemoveCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private Task AddAsync() => AddAsync(WorkspaceEditMode.New);

    [RelayCommand]
    private Task OpenExistingAsync() => AddAsync(WorkspaceEditMode.OpenExisting);

    private async Task AddAsync(WorkspaceEditMode mode)
    {
        if (await _dialogs.EditWorkspaceAsync(new WorkspaceEditViewModel(_settings, null, mode, _dialogs)) is not { } result)
        {
            return;
        }

        Error = string.Empty;
        var workspace = new Workspace(result.Name, result.Path);
        if (mode == WorkspaceEditMode.New)
        {
            // The folder and its structure are made now, so a problem (no permission, bad path) shows up here and not at the next start.
            try
            {
                await new RootFolderService().EnsureStructureAsync(result.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Error = Loc.F("workspaces.createFailed", result.Path, ex.Message);
                return;
            }

            await WorkspaceMarker.WriteAsync(result.Path, workspace.Id, workspace.Name, replace: true);
        }
        else
        {
            // An opened workspace keeps the identity it has in its marker file, unless that id is already in the list
            // (a copy of a folder that is listed): then the copy is a workspace of its own and gets its own id.
            var marker = await WorkspaceMarker.ReadAsync(result.Path);
            if (marker is { Id.Length: > 0 } && !_settings.Workspaces.Any(w => w.Id == marker.Id))
            {
                workspace.Id = marker.Id;
            }

            await WorkspaceMarker.WriteAsync(result.Path, workspace.Id, workspace.Name, replace: marker?.Id != workspace.Id);
        }

        result.ApplyMcpOptions(workspace);
        _settings.Workspaces.Add(workspace);
        if (await TrySaveAsync())
        {
            Refresh(workspace);
        }
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task EditAsync()
    {
        if (SelectedRow is not { } row
            || await _dialogs.EditWorkspaceAsync(new WorkspaceEditViewModel(_settings, row.Workspace, WorkspaceEditMode.Edit, _dialogs)) is not { } result)
        {
            return;
        }

        var workspace = row.Workspace;
        WorkspaceCatalog.Update(_settings, workspace, result.Name, result.Path);
        result.ApplyMcpOptions(workspace); // after Update: what was entered wins over the reset done when the folder changes
        if (!await TrySaveAsync())
        {
            return;
        }

        // The marker only carries the name along (best effort).
        if (await WorkspaceMarker.ReadAsync(workspace.Path) is { } marker && marker.Id == workspace.Id && marker.Name != workspace.Name)
        {
            await WorkspaceMarker.WriteAsync(workspace.Path, workspace.Id, workspace.Name, replace: true, createIfMissing: false);
        }

        Refresh(workspace);
        if (row.IsActive && !await _switcher.SwitchAsync())
        {
            Error = Loc.T("workspaces.reloadFailed"); // the saved changes apply at the next start
        }
    }

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private async Task RemoveAsync()
    {
        if (SelectedRow is not { } row
            || !await _dialogs.ConfirmAsync(Loc.T("workspaces.remove"), Loc.F("workspaces.removeConfirm", row.Name))
            || !WorkspaceCatalog.Remove(_settings, row.Workspace))
        {
            return;
        }

        if (await TrySaveAsync())
        {
            Refresh(WorkspaceCatalog.GetActive(_settings));
        }
    }

    [RelayCommand(CanExecute = nameof(CanSwitch))]
    private async Task SwitchAsync()
    {
        if (SelectedRow is not { } row)
        {
            return;
        }

        Error = string.Empty;
        if (!Directory.Exists(row.Path))
        {
            Error = Loc.F("workspaces.folderMissing", row.Path);
            return;
        }

        var previous = _settings.ActiveWorkspace;
        WorkspaceCatalog.Activate(_settings, row.Name);
        if (!await TrySaveAsync())
        {
            return;
        }

        if (await _switcher.SwitchAsync())
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        // Not switched (unsaved text that could not be saved, or the folder could not be loaded): the old workspace stays active.
        _settings.ActiveWorkspace = previous;
        await TrySaveAsync();
        Refresh(row.Workspace);
        Error = Loc.T("workspaces.switchFailed");
    }

    /// <summary>Writes only the workspace fields, on top of what is stored now, so nothing else in settings.json is lost.</summary>
    private async Task<bool> TrySaveAsync()
    {
        Error = string.Empty;
        try
        {
            var stored = await _settingsService.LoadAsync();
            stored.Workspaces = _settings.Workspaces;
            stored.ActiveWorkspace = _settings.ActiveWorkspace;
            await _settingsService.SaveAsync(stored);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = Loc.F("settings.saveFailed", ex.Message);
            return false;
        }
    }
}
