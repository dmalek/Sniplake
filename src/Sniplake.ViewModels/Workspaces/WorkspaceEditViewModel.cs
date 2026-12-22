using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;

namespace Sniplake.ViewModels.Workspaces;

/// <summary>How the dialog treats the folder: a new workspace is created inside a chosen folder, an existing one is opened as it is.</summary>
public enum WorkspaceEditMode
{
    /// <summary>Name and the folder to create the workspace in; the workspace gets its own subfolder named after it.</summary>
    New,

    /// <summary>Choose a folder that already is a workspace (for example from another computer or a backup).</summary>
    OpenExisting,

    /// <summary>Change name, folder and AI options of a workspace in the list.</summary>
    Edit,
}

/// <summary>What the person entered for a workspace.</summary>
public sealed record WorkspaceEditResult(
    string Name, string Path, bool McpEnabled, bool McpAllowCreate, bool McpAllowEdit, bool McpTagNewDocuments, bool McpAllowImport)
{
    /// <summary>Copies the AI options to the workspace (name and path go through <see cref="WorkspaceCatalog"/>).</summary>
    public void ApplyMcpOptions(Workspace workspace)
    {
        workspace.McpEnabled = McpEnabled;
        workspace.McpAllowCreate = McpAllowCreate;
        workspace.McpAllowEdit = McpAllowEdit;
        workspace.McpTagNewDocuments = McpTagNewDocuments;
        workspace.McpAllowImport = McpAllowImport;
    }
}

/// <summary>Edits a workspace (new, opened or existing): name, root folder and what the AI may do in it.</summary>
public sealed partial class WorkspaceEditViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly Workspace? _editing;
    private readonly IDialogService _dialogs;

    public WorkspaceEditViewModel(AppSettings settings, Workspace? editing, WorkspaceEditMode mode, IDialogService dialogs)
    {
        _settings = settings;
        _editing = editing;
        Mode = mode;
        _dialogs = dialogs;
        Title = Loc.T(mode switch
        {
            WorkspaceEditMode.New => "workspaces.add",
            WorkspaceEditMode.OpenExisting => "workspaces.openExisting.title",
            _ => "workspaces.edit",
        });
        PathLabel = Loc.T(mode == WorkspaceEditMode.New ? "workspaces.location" : "settings.rootFolder");
        _name = editing?.Name ?? string.Empty;
        _path = mode == WorkspaceEditMode.New ? DefaultLocation() : editing?.Path ?? string.Empty;
        _mcpEnabled = editing?.McpEnabled ?? true;
        _mcpAllowCreate = editing?.McpAllowCreate ?? true;
        _mcpAllowEdit = editing?.McpAllowEdit ?? true;
        _mcpTagNewDocuments = editing?.McpTagNewDocuments ?? false;
        _mcpAllowImport = editing?.McpAllowImport ?? false;
    }

    public WorkspaceEditMode Mode { get; }

    public string Title { get; }

    public string NameLabel { get; } = Loc.T("common.name");

    public string PathLabel { get; }

    public string ChooseLabel { get; } = Loc.T("settings.choose");

    public string McpTitle { get; } = Loc.T("settings.mcp");

    public string McpEnableLabel { get; } = Loc.T("mcp.enable");

    public string McpEnableHint { get; } = Loc.T("mcp.enableDesc");

    public string McpCreateLabel { get; } = Loc.T("mcp.allowCreate");

    public string McpEditLabel { get; } = Loc.T("mcp.allowEdit");

    public string McpImportLabel { get; } = Loc.T("mcp.allowImport");

    public string McpImportHint { get; } = Loc.T("mcp.allowImportDesc");

    public string McpTagNewLabel { get; } = Loc.T("mcp.tagNewNotes");

    public string McpTagNewHint { get; } = Loc.T("mcp.tagNewNotesDesc");

    public string OkLabel { get; } = Loc.T("common.ok");

    public string CancelLabel { get; } = Loc.T("common.cancel");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(HasPreview))]
    private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(HasPreview))]
    private string _path;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeMcpOptions), nameof(CanTagNew))]
    private bool _mcpEnabled;

    [ObservableProperty]
    private bool _mcpAllowCreate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTagNew))]
    private bool _mcpAllowEdit;

    [ObservableProperty]
    private bool _mcpTagNewDocuments;

    [ObservableProperty]
    private bool _mcpAllowImport;

    /// <summary>The options below the main switch only apply while AI access is on for the workspace.</summary>
    public bool CanChangeMcpOptions => McpEnabled;

    public bool CanTagNew => McpEnabled && McpAllowEdit;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = string.Empty;

    public bool HasError => Error.Length > 0;

    /// <summary>Where a new workspace will be created (only for a new one).</summary>
    public string Preview => Mode == WorkspaceEditMode.New && TargetPath() is { Length: > 0 } target ? Loc.F("workspaces.willCreate", target) : string.Empty;

    public bool HasPreview => Preview.Length > 0;

    /// <summary>
    /// Where a new workspace is offered: next to the existing ones, i.e. the folder that holds the active workspace
    /// (or Documents). Never inside a workspace.
    /// </summary>
    private string DefaultLocation()
    {
        var candidates = new List<string>();
        if (WorkspaceCatalog.GetActive(_settings)?.Path is { Length: > 0 } active)
        {
            candidates.Add(System.IO.Path.GetDirectoryName(active.TrimEnd('\\', '/')) ?? string.Empty);
        }

        candidates.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        foreach (var candidate in candidates)
        {
            try
            {
                if (candidate.Length > 0 && !WorkspaceLocation.IsInsideWorkspace(_settings, candidate))
                {
                    return candidate;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // unreadable: try the next one
            }
        }

        return string.Empty;
    }

    /// <summary>The root folder that is about to be used: for a new workspace the subfolder inside the chosen location.</summary>
    private string TargetPath() =>
        Mode == WorkspaceEditMode.New ? WorkspaceLocation.CombineForNew(Path, Name) : Path.Trim();

    /// <summary>Asks for the folder (the location of a new workspace, the root of an existing one) and, for an opened one, takes its name.</summary>
    [RelayCommand]
    public async Task BrowseAsync()
    {
        var chosen = await _dialogs.PickFolderAsync(Loc.T(Mode == WorkspaceEditMode.New ? "workspaces.chooseLocation" : "setup.chooseRoot"));
        if (chosen is null)
        {
            return;
        }

        Path = chosen;
        if (Mode == WorkspaceEditMode.OpenExisting)
        {
            // The name the workspace was given where it came from, if its marker file has one.
            var marker = await WorkspaceMarker.ReadAsync(chosen);
            Name = WorkspaceLocation.SuggestName(_settings, chosen, marker?.Name);
        }
        else if (Name.Trim().Length == 0 && Mode != WorkspaceEditMode.New)
        {
            Name = System.IO.Path.GetFileName(chosen.TrimEnd('\\', '/'));
        }
    }

    /// <summary>Checks what was entered; the result when it is usable, otherwise null and <see cref="Error"/> says why.</summary>
    public WorkspaceEditResult? TryBuild()
    {
        Error = string.Empty;
        var name = Name.Trim();
        var path = TargetPath();
        if (Mode == WorkspaceEditMode.New && path.Length == 0 && name.Length > 0)
        {
            Error = Loc.T(Path.Trim().Length == 0 ? "workspaces.error.PathEmpty" : "workspaces.error.PathNotAbsolute");
            return null;
        }

        var problem = WorkspaceCatalog.Validate(_settings, name, path, _editing);
        if (problem != WorkspaceError.None)
        {
            Error = Loc.T("workspaces.error." + problem);
            return null;
        }

        if (FolderProblem(path) is { } folderProblem)
        {
            Error = Loc.T(folderProblem);
            return null;
        }

        // Creating, editing and importing work through the shared tag, so they need a usable one.
        var create = McpAllowCreate && McpEnabled;
        var edit = McpAllowEdit && McpEnabled;
        var import = McpAllowImport && McpEnabled;
        if ((create || edit || import) && McpSettingsRules.NormalizeTag(_settings.McpDocumentTag) is null)
        {
            Error = Loc.T("mcp.tagRequiredInSettings");
            return null;
        }

        return new WorkspaceEditResult(name, path, McpEnabled, create, edit, McpTagNewDocuments && CanTagNew, import);
    }

    /// <summary>The key of the message when the folder does not suit the mode, otherwise null.</summary>
    private string? FolderProblem(string path)
    {
        try
        {
            var state = WorkspaceLocation.Inspect(path);
            if (Mode == WorkspaceEditMode.New && WorkspaceLocation.IsInsideWorkspace(_settings, Path))
            {
                return "workspaces.error.LocationIsWorkspace";
            }

            return Mode switch
            {
                WorkspaceEditMode.New when state == FolderState.Workspace => "workspaces.error.FolderIsWorkspace",
                WorkspaceEditMode.New when state == FolderState.NotEmpty => "workspaces.error.FolderNotEmpty",
                WorkspaceEditMode.OpenExisting when state != FolderState.Workspace => "workspaces.error.NotWorkspace",
                _ => null,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "workspaces.error.FolderUnreadable";
        }
    }
}
