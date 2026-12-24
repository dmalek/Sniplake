using Sniplake.Core.Localization;
using Sniplake.ViewModels.Actions;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.ImportLog;
using Sniplake.ViewModels.McpLog;
using Sniplake.ViewModels.Navigation;
using Sniplake.ViewModels.Search;
using Sniplake.ViewModels.SidePanel;
using Sniplake.ViewModels.ActionsPage;
using Sniplake.ViewModels.Templates;

namespace Sniplake.ViewModels.Layout;

/// <summary>
/// The areas of the main form and where they go. Replace a placeholder with the real component here when it is built;
/// to move an area, change its order or width. The form itself does not change.
/// </summary>
public static class MainLayout
{
    public const string Navigation = "navigation";
    public const string Folders = "folders";
    public const string Documents = "documents";
    public const string Editor = "editor";
    public const string SidePanel = "sidepanel";
    public const string SideRail = "siderail";

    private static async Task ShowWorkspacesAsync(Workspaces.WorkspacesViewModel workspaces, IDialogService dialogs)
    {
        await workspaces.LoadAsync();
        await dialogs.ShowWorkspacesAsync(workspaces);
    }

    /// <summary>Edits the profile of the user and keeps it: in the settings file (when there is one) and in what signs new documents.</summary>
    private static async Task EditProfileAsync(WorkspaceSession session, IDialogService dialogs)
    {
        var settings = session.SettingsService is { } service ? await service.LoadAsync() : session.Settings;
        var edited = await dialogs.EditProfileAsync(new UserProfileViewModel(settings.Profile));
        if (edited is null)
        {
            return;
        }

        edited.EnsureId();
        settings.Profile = edited;
        if (session.SettingsService is { } saveTo)
        {
            await saveTo.SaveAsync(settings);
        }

        session.Settings.Profile = edited;
        session.Author.Apply(edited);
    }

    /// <summary>Opens the dialog for a new workspace without the list.</summary>
    private static async Task AddWorkspaceAsync(Workspaces.WorkspacesViewModel workspaces)
    {
        await workspaces.LoadAsync();
        await workspaces.AddCommand.ExecuteAsync(null);
    }

    /// <summary>Opens the dialog of the active workspace (it is the one selected after loading) without the list.</summary>
    private static async Task EditActiveWorkspaceAsync(Workspaces.WorkspacesViewModel workspaces)
    {
        await workspaces.LoadAsync();
        await workspaces.EditCommand.ExecuteAsync(null);
    }

    public static IReadOnlyList<PaneViewModel> CreateDefaultPanes(WorkspaceContext workspace, IDialogService? dialogs = null, IEditorWindowService? windows = null, IFileLauncher? launcher = null, IMcpLogWindowService? logWindows = null, IImportLogWindowService? importLogWindows = null)
    {
        importLogWindows ??= new NoImportLogWindow();
        logWindows ??= new NoMcpLogWindow();
        var navigation = new NavigationPaneViewModel(workspace);
        var folders = new FolderTreePaneViewModel(workspace, navigation);
        var documents = new DocumentListPaneViewModel(workspace, navigation, folders);
        var editor = new EditorPaneViewModel(workspace, documents, dialogs);
        var commands = new ContentCommands(workspace, navigation, folders, documents, editor.Editor, dialogs ?? new NoDialogs(), windows);
        folders.Commands = commands;
        commands.Launcher = launcher;
        documents.Commands = commands;
        editor.Editor.Commands = commands;
        editor.Editor.Launcher = launcher;
        workspace.DocumentsChanged += (_, _) =>
        {
            _ = documents.RefreshAsync(); // the list shows the new status and type
            _ = folders.RefreshAsync(); // and the "Out for" view of the tree the new hand-off
        };
        workspace.DocumentSaved += (_, _) => _ = documents.RefreshAsync(); // the line of the item shows the start of the saved text
        var historyCard = new HistoryCardViewModel(workspace, editor.Editor, windows, dialogs);
        var sidePanel = new SidePanelPaneViewModel([new PropertiesCardViewModel(editor.Editor), new OutlineCardViewModel(editor.Editor), historyCard, new AiActivityCardViewModel(workspace, logWindows.Show)]);
        // A click on a block of the authorship view opens the version that wrote it in the history.
        editor.Editor.VersionRequested += (_, versionId) =>
        {
            sidePanel.Show(historyCard);
            _ = historyCard.SelectVersionAsync(versionId);
        };
        var rail = new SideRailPaneViewModel(sidePanel);
        var projectHome = new Projects.ProjectHomePaneViewModel(workspace, navigation, folders, documents, [documents, editor, sidePanel, rail]) { Commands = commands };
        var workbenchHome = new Projects.WorkbenchHomePaneViewModel(workspace, navigation, folders, [documents, editor, sidePanel, rail]) { Commands = commands };
        // The search page takes the place of the folders, the list and the editor while the Search section is chosen.
        var search = new SearchPaneViewModel(workspace, navigation, [folders, documents, editor, sidePanel, rail]);
        var templates = new TemplatesPaneViewModel(workspace, navigation, [folders, documents, editor, sidePanel, rail], dialogs ?? new NoDialogs());
        var actionsPage = new ActionsPaneViewModel(workspace, navigation, [folders, documents, editor, sidePanel, rail], dialogs ?? new NoDialogs());
        var mcpLog = new McpLogPaneViewModel(workspace, navigation, [folders, documents, editor, sidePanel, rail], dialogs ?? new NoDialogs(), logWindows);
        logWindows.ShowInMainWindow = () => navigation.Select(MainSection.AiLog);
        var importLog = new ImportLogPaneViewModel(workspace, navigation, [folders, documents, editor, sidePanel, rail], dialogs ?? new NoDialogs(), importLogWindows);
        importLogWindows.ShowInMainWindow = () => navigation.Select(MainSection.ImportLog);
        var opener = new SearchResultOpener(navigation, folders, documents);
        search.OpenRequested += (_, result) => _ = opener.OpenAsync(result);
        // Settings and Workspaces of the navigation are dialogs.
        var dialogService = dialogs ?? new NoDialogs();
        var switcher = new Workspaces.WorkspaceSwitcher(workspace, editor.Editor, windows ?? new NoEditorWindows());
        navigation.ActionRequested += (_, section) =>
        {
            if (workspace.Current is not { } session)
            {
                return;
            }

            if (section == MainSection.Settings)
            {
                _ = dialogService.EditSettingsAsync(new Settings.SettingsViewModel(session));
            }
            else if (section == MainSection.User)
            {
                _ = EditProfileAsync(session, dialogService);
            }
            else if (section == MainSection.Workspaces && session.SettingsService is { } settingsService)
            {
                _ = ShowWorkspacesAsync(new Workspaces.WorkspacesViewModel(settingsService, switcher, dialogService), dialogService);
            }
            else if (section == MainSection.NewWorkspace && session.SettingsService is { } newService)
            {
                _ = AddWorkspaceAsync(new Workspaces.WorkspacesViewModel(newService, switcher, dialogService));
            }
            else if (section == MainSection.WorkspaceSettings && session.SettingsService is { } activeService)
            {
                _ = EditActiveWorkspaceAsync(new Workspaces.WorkspacesViewModel(activeService, switcher, dialogService));
            }
        };
        var editorWindows = windows ?? new NoEditorWindows();
        search.OpenInWindowRequested += (_, result) =>
        {
            if (result.Document?.RelativePath is { } path)
            {
                editorWindows.Open(path);
            }
        };
        return
        [
            navigation,
            folders,
            documents,
            projectHome,
            workbenchHome,
            editor,
            sidePanel,
            rail,
            search,
            templates,
            actionsPage,
            mcpLog,
            importLog,
        ];
    }
}
