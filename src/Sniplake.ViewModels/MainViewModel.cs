using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Sniplake.Core.Localization;
using CommunityToolkit.Mvvm.Input;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;
using Sniplake.ViewModels.SidePanel;

namespace Sniplake.ViewModels;

/// <summary>The main form: loads the workspace, says which one is open and holds the panes the form lays out.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly WorkspaceContext _workspace;
    private readonly NavigationPaneViewModel? _navigation;

    public MainViewModel(WorkspaceContext workspace, IEnumerable<PaneViewModel> panes)
    {
        _workspace = workspace;
        _statusText = Loc.T("workspace.loading");
        _workspace.Changed += (_, _) => ShowResult(_workspace.LastResult);
        Panes = new ObservableCollection<PaneViewModel>(panes.OrderBy(pane => pane.Order));
        StatusBar = new StatusBarViewModel(workspace);
        _navigation = Panes.OfType<NavigationPaneViewModel>().FirstOrDefault();
        var sidePanel = Panes.OfType<SidePanelPaneViewModel>().FirstOrDefault();
        var sections = _navigation is null
            ? []
            : _navigation.PrimaryItems.Concat(_navigation.ToolItems)
                .Where(item => item.Section is MainSection.Projects or MainSection.Search or MainSection.Templates or MainSection.Actions)
                .Select(item => ViewMenuEntry.ForSection(item, _navigation));
        var panels = sidePanel is null ? [] : sidePanel.Cards.Select(card => ViewMenuEntry.ForCard(card, sidePanel)).ToList();
        var menu = sections.ToList();
        if (menu.Count > 0 && panels.Count > 0)
        {
            menu.Add(ViewMenuEntry.Separator()); // between the pages and the panels
        }

        ViewMenu = [.. menu, .. panels];
    }

    public string FileMenuTitle { get; } = Loc.T("menu.file");

    public string WorkspacesLabel { get; } = Loc.T("menu.workspaces");

    public string NewWorkspaceLabel { get; } = Loc.T("menu.newWorkspace");

    public string WorkspaceSettingsLabel { get; } = Loc.T("menu.workspaceSettings");

    public string NewProjectLabel { get; } = Loc.T("menu.newProjectItem");

    public string ExistingProjectLabel { get; } = Loc.T("menu.existingProjectItem");

    /// <summary>The same dialog as the button above the tree; the workbench is shown first so the new project is seen.</summary>
    [RelayCommand]
    private Task NewProject() => RunProjectCommandAsync(commands => commands.NewRootAsync());

    [RelayCommand]
    private Task ExistingProject() => RunProjectCommandAsync(commands => commands.AddExistingProjectAsync());

    private Task RunProjectCommandAsync(Func<Actions.ContentCommands, Task> run)
    {
        var commands = Panes.OfType<Folders.FolderTreePaneViewModel>().FirstOrDefault()?.Commands;
        if (commands is null || !IsLoaded)
        {
            return Task.CompletedTask;
        }

        _navigation?.Select(MainSection.Projects);
        return run(commands);
    }

    public string SettingsLabel { get; } = Loc.T("menu.appSettings");

    [RelayCommand]
    private void OpenWorkspaces() => _navigation?.RequestAction(MainSection.Workspaces);

    [RelayCommand]
    private void NewWorkspace() => _navigation?.RequestAction(MainSection.NewWorkspace);

    [RelayCommand]
    private void OpenWorkspaceSettings() => _navigation?.RequestAction(MainSection.WorkspaceSettings);

    [RelayCommand]
    private void OpenSettings() => _navigation?.RequestAction(MainSection.Settings);

    public string ExitLabel { get; } = Loc.T("menu.exit");

    public string ToolsMenuTitle { get; } = Loc.T("menu.tools");

    public string AiConfigLabel { get; } = Loc.T("menu.aiConfig");

    public string AiLogLabel { get; } = Loc.T("tray.logs.mcp");

    [RelayCommand]
    private void OpenAiLog() => _navigation?.Select(MainSection.AiLog);

    public string ImportLogLabel { get; } = Loc.T("importLog.title");

    [RelayCommand]
    private void OpenImportLog() => _navigation?.Select(MainSection.ImportLog);

    public string McpCleanupLabel { get; } = Loc.T("menu.mcpCleanup");

    /// <summary>The view model of the Tools dialog that tidies the MCP backup copies and request log.</summary>
    public McpCleanup.McpCleanupViewModel CreateMcpCleanup(Dialogs.IDialogService dialogs) => new(_workspace, dialogs);

    public string HelpMenuTitle { get; } = Loc.T("menu.help");

    public string AboutLabel { get; } = Loc.T("menu.about");

    public string ViewMenuTitle { get; } = Loc.T("menu.view");

    /// <summary>The View menu: the workbench, search, templates and actions pages, a separator, then the panels on the right (the cards of the side panel).</summary>
    public IReadOnlyList<ViewMenuEntry> ViewMenu { get; }

    /// <summary>The areas of the form, left to right.</summary>
    public ObservableCollection<PaneViewModel> Panes { get; }

    /// <summary>The right end of the status bar: AI mark, workspace and AI focus.</summary>
    public StatusBarViewModel StatusBar { get; }

    [ObservableProperty]
    private string _statusText;

    [ObservableProperty]
    private bool _isLoaded;

    public async Task InitializeAsync() => ShowResult(await _workspace.LoadAsync());

    /// <summary>Says which workspace is open, or why it could not be opened; runs again whenever the workspace is reloaded or switched.</summary>
    private void ShowResult(WorkspaceLoadResult? result)
    {
        if (result is null)
        {
            return;
        }

        IsLoaded = result.Succeeded;
        StatusText = result.Session is { } session
            ? Loc.F("workspace.loaded", session.Workspace.Name, session.Paths.Root)
            : Loc.F("workspace.loadFailed", result.Detail ?? result.Error.ToString());
    }
}
