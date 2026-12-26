using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Actions;

/// <summary>
/// Creating, renaming, moving and deleting documents, folders and projects: what the context menus of the tree and the
/// list (and the buttons above them) do. Each action asks what it needs through <see cref="IDialogService"/>, does the work with
/// the Core services (so the files, headers and recycle bin are the same as in the Windows app), refreshes the tree and the list
/// and keeps the editor right: a document with unsaved changes is never touched without asking, and an open document that the action
/// affects is closed first (or opened again at its new place).
/// </summary>
public sealed partial class ContentCommands : ObservableObject
{
    private readonly WorkspaceContext _workspace;
    private readonly NavigationPaneViewModel _navigation;
    private readonly FolderTreePaneViewModel _tree;
    private readonly DocumentListPaneViewModel _list;
    private readonly DocumentEditorViewModel _editor;
    private readonly IDialogService _dialogs;
    private readonly IEditorWindowService _windows;

    public ContentCommands(
        WorkspaceContext workspace, NavigationPaneViewModel navigation, FolderTreePaneViewModel tree,
        DocumentListPaneViewModel list, DocumentEditorViewModel editor, IDialogService dialogs, IEditorWindowService? windows = null)
    {
        _windows = windows ?? new NoEditorWindows();
        _workspace = workspace;
        _navigation = navigation;
        _tree = tree;
        _list = list;
        _editor = editor;
        _dialogs = dialogs;
        Actions = new DocumentActions(workspace, list, dialogs);
        _navigation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NavigationPaneViewModel.SelectedSection))
            {
                OnPropertyChanged(nameof(NewRootLabel));
                OnPropertyChanged(nameof(CanCreateRoot));
            }
        };
    }

    /// <summary>The Actions menu of the context menu of a document.</summary>
    public DocumentActions Actions { get; }

    /// <summary>The editor of the main window: the menus of the list reach its boxes, flag and tag through it.</summary>
    public DocumentEditorViewModel Editor => _editor;

    /// <summary>Opens files in their apps and in the file manager; null where that is not possible (the commands then do nothing).</summary>
    public IFileLauncher? Launcher { get; set; }

    public string OpenExternalLabel { get; } = Loc.T("menu.openExternal");

    public string ShowInExplorerLabel { get; } = Loc.T("menu.showInExplorer");

    public string CopyNameLabel { get; } = Loc.T("menu.copyName");

    /// <summary>Copies the selected document's name to the clipboard.</summary>
    [RelayCommand]
    private async Task CopyName()
    {
        if (_list.SelectedItem is { IsBin: false } item)
        {
            await _dialogs.CopyToClipboardAsync(item.Title);
        }
    }

    public string StatusMenuLabel { get; } = Loc.T("status.field");

    public string StatusSetToLabel { get; } = Loc.T("status.setTo");

    /// <summary>Opens the selected document's file in its external app.</summary>
    [RelayCommand]
    private Task OpenExternal() => LaunchAsync(Launcher is null ? null : path => Launcher.Open(path));

    /// <summary>Shows the selected document's file in the file manager.</summary>
    [RelayCommand]
    private Task ShowInExplorer() => LaunchAsync(Launcher is null ? null : path => Launcher.Reveal(path));

    /// <summary>The file of a document; a document of a project from elsewhere lies in that project's own folder, not in <c>projects/</c>.</summary>
    private static string FileOf(WorkspaceSession session, string itemPath)
    {
        var slash = itemPath.IndexOf('/');
        var project = slash < 0 ? itemPath : itemPath[..slash];
        var rest = slash < 0 ? string.Empty : itemPath[(slash + 1)..].Replace('/', Path.DirectorySeparatorChar);
        return Path.Combine(session.Paths.Locations.FolderOf(project), rest);
    }

    /// <summary>Opens the selected project's or folder's own folder in the file manager.</summary>
    [RelayCommand]
    private async Task ShowFolderInExplorer()
    {
        if (Launcher is null || _tree.SelectedNode is not { CanShowInExplorer: true } node || _workspace.Current is not { } session)
        {
            return;
        }

        var folder = FileOf(session, node.Path);
        if (!Directory.Exists(folder) || !Launcher.Open(folder))
        {
            await _dialogs.ShowErrorAsync(Loc.T("menu.openExternalFailed"));
        }
    }

    private async Task LaunchAsync(Func<string, bool>? launch)
    {
        if (launch is null || _list.SelectedItem is not { IsBin: false } item || _workspace.Current is not { } session)
        {
            return;
        }

        var file = FileOf(session, item.Path);
        if (!File.Exists(file) || !launch(file))
        {
            await _dialogs.ShowErrorAsync(Loc.T("menu.openExternalFailed"));
        }
    }

    /// <summary>The folders and documents can be changed in the sections that show them (the workbench).</summary>
    public bool CanCreateRoot => _navigation.SelectedSection is MainSection.Projects;

    /// <summary>The label of the button above the tree: a new project in the workbench.</summary>
    public string NewRootLabel => Loc.T("menu.newProject");

    public string AddExistingLabel => Loc.T("project.addExisting");

    // ---- Create ----------------------------------------------------------------------------------------------------

    /// <summary>A new project.</summary>
    [RelayCommand]
    public Task NewRootAsync() => RunAsync(async session =>
    {
        // The same dialog as the project properties: name, description, document types, statuses, recycle bin and history.
        if (await _dialogs.EditProjectAsync(new ProjectInfo(string.Empty), isNew: true) is not { } created
            || Clean(created.Name) is not { Length: > 0 } project)
        {
            return;
        }

        await session.ProjectFolders.CreateAsync(project);
        await ApplyProjectInfoAsync(session, project, created);
        await ShowAsync(project);
    });

    /// <summary>A folder that already holds documents becomes a project of the workspace, where it is (nothing is copied or moved).</summary>
    [RelayCommand]
    public Task AddExistingProjectAsync() => RunAsync(async session =>
    {
        if (await _dialogs.PickFolderAsync(Loc.T("project.addExistingPick")) is not { Length: > 0 } folder
            || await _dialogs.PromptAsync(Loc.T("project.addExisting").TrimEnd('…'), Loc.T("project.addExistingName"), ProjectRegistry.SuggestName(folder)) is not { } entered
            || Clean(entered) is not { Length: > 0 } name)
        {
            return;
        }

        await ProjectRegistry.AddAsync(session.Paths, name, folder);
        await ShowAsync(name);
    });

    /// <summary>Switches the chosen project off (it stays listed, nothing of it is loaded, the AI tools do not see it) or on again.</summary>
    [RelayCommand]
    public Task ToggleProjectEnabledAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { IsProject: true } project)
        {
            return;
        }

        var enable = project.IsDisabled;
        if (!enable && !project.CanDisable)
        {
            return;
        }

        if (!enable && !await PrepareAsync(path => IsAtOrBelow(path, project.Path)))
        {
            return;
        }

        await ProjectRegistry.SetEnabledAsync(session.Paths, project.Path, enable);
        await ShowAsync(project.Path);
    });

    /// <summary>Takes the chosen project from elsewhere out of the workspace. Its folder and documents are not touched.</summary>
    [RelayCommand]
    public Task RemoveFromWorkspaceAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { ShowRemoveFromWorkspace: true } project
            || !await _dialogs.ConfirmAsync(Loc.T("project.removeFromWorkspace"), Loc.F("project.removeAsk", project.Title))
            || !await PrepareAsync(path => IsAtOrBelow(path, project.Path)))
        {
            return;
        }

        await ProjectRegistry.RemoveAsync(session.Paths, project.Path);
        await FocusDeletedAsync(session, project.Path);
        await ShowAsync(null);
    });

    /// <summary>
    /// Saves the properties of a project: name and description, the recycle bin and history switches, the statuses and the document
    /// types (turned on or off, with their folders and templates, and their order).
    /// </summary>
    private static async Task ApplyProjectInfoAsync(WorkspaceSession session, string project, ProjectInfo info)
    {
        await session.ProjectInfos.SetAsync(project, info with { Name = project });
        await session.ProjectInfos.SetFeaturesAsync(project, info.RecycleBinEnabled, info.HistoryEnabled);
        await session.ProjectInfos.SetStatusesAsync(project, ProjectStatuses.EnabledOf(info));
        await session.Kinds.ApplyAsync(project, info);
    }

    /// <summary>
    /// The properties of the project chosen in the tree. A changed name renames the project folder; turning the history or the
    /// recycle bin off asks what happens to what they hold; turning a status off asks what happens to the documents that still have it.
    /// </summary>
    [RelayCommand]
    public Task ProjectPropertiesAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { IsProject: true } node)
        {
            return;
        }

        var project = node.Path;
        var current = await session.ProjectInfos.GetAsync(project);
        if (await _dialogs.EditProjectAsync(current, isNew: false) is not { } entered || Clean(entered.Name) is not { Length: > 0 } name)
        {
            return;
        }

        var edited = entered with { Name = name };
        if (!ProjectInfoChanges.Differ(current, edited))
        {
            return;
        }

        // Turning the recycle bin or the history off: the person decides whether what they hold so far stays or goes.
        var emptyBin = false;
        if (current.RecycleBinEnabled && !edited.RecycleBinEnabled && session.Bin.Count(project) is var binCount and > 0)
        {
            if (await _dialogs.ConfirmOrCancelAsync(Loc.T("project.properties"), Loc.F("project.binOffAsk", binCount)) is not { } keep)
            {
                return;
            }

            emptyBin = !keep;
        }

        var deleteHistory = false;
        if (current.HistoryEnabled && !edited.HistoryEnabled && session.ProjectInfos.CountHistoryVersions(project) > 0)
        {
            if (await _dialogs.ConfirmOrCancelAsync(Loc.T("project.properties"), Loc.T("project.historyOffAsk")) is not { } keep)
            {
                return;
            }

            deleteHistory = !keep;
        }

        // Turning a status off: the documents that still have it are moved to another status or deleted.
        var documents = ProjectDocumentCounts.DocumentsOf((await session.ProjectDocuments.LoadAllAsync()).Documents, project).ToList();
        var turnedOff = ProjectStatuses.EnabledOf(current).Except(ProjectStatuses.EnabledOf(edited))
            .Select(status => new StatusInUse(status, ProjectDocumentCounts.WithStatus(documents, status).Count()))
            .Where(x => x.Count > 0).ToList();
        IReadOnlyDictionary<DocumentStatus, DocumentStatus?>? moves = null;
        if (turnedOff.Count > 0)
        {
            moves = await _dialogs.ChooseStatusMovesAsync(turnedOff, ProjectStatuses.EnabledOf(edited));
            if (moves is null)
            {
                return;
            }
        }

        var renaming = !name.Equals(project, StringComparison.Ordinal);
        if ((renaming || moves is not null) && !await PrepareAsync(path => IsAtOrBelow(path, project)))
        {
            return;
        }

        foreach (var (from, to) in moves ?? new Dictionary<DocumentStatus, DocumentStatus?>())
        {
            foreach (var document in ProjectDocumentCounts.WithStatus(documents, from).Where(d => d.RelativePath is not null))
            {
                if (to is { } target)
                {
                    await session.ProjectDocumentService.SetStatusAsync(document.RelativePath!, target);
                }
                else
                {
                    await DeleteProjectDocumentAsync(session, document.RelativePath!);
                }
            }
        }

        var path = project;
        if (renaming)
        {
            path = node.IsExternal
                ? await RenameExternalProjectAsync(session, project, name)
                : await session.ProjectFolders.RenameAsync(project, name);
            await FocusFollowsAsync(session, project, path);
        }

        await ApplyProjectInfoAsync(session, path, edited);
        if (deleteHistory && !edited.HistoryEnabled)
        {
            await session.ProjectInfos.DeleteHistoryAsync(path);
        }

        if (emptyBin && !edited.RecycleBinEnabled)
        {
            await session.Bin.EmptyAsync(path);
        }

        await ShowAsync(path);
    });

    /// <summary>
    /// The properties of the folder chosen in the tree (a folder inside a project): the name shown, a description, an icon and a colour,
    /// kept in the folder's <c>.sniplake-folder.json</c>. The folder on disk is not renamed.
    /// </summary>
    [RelayCommand]
    public Task FolderPropertiesAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { CanEditProperties: true } folder)
        {
            return;
        }

        var current = await session.FolderInfos.GetAsync(folder.Path);
        if (await _dialogs.EditFolderAsync(folder.Title, current) is not { } entered)
        {
            return;
        }

        await session.FolderInfos.SetAsync(folder.Path, entered);
        await ShowAsync(folder.Path);
    });

    /// <summary>A new folder inside the folder chosen in the tree.</summary>
    [RelayCommand]
    public Task NewFolderAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { CanCreateFolderIn: true } parent)
        {
            return;
        }

        var title = Loc.T("menu.newFolder");
        var prompt = Loc.F("main.newFolderPrompt", Loc.F("main.inFolder", parent.Title));
        var input = await _dialogs.PromptAsync(title, prompt);
        if (input is null || Clean(input) is not { Length: > 0 } name)
        {
            return;
        }

        var path = parent.Path + "/" + name;
        await FoldersOf(session).CreateAsync(path);
        await ShowAsync(path);
    });

    /// <summary>A new document in the folder chosen in the tree; in a project, in its first document folder.</summary>
    [RelayCommand]
    public Task NewDocumentAsync() => CreateDocumentAsync();

    /// <summary>A new document like <see cref="NewDocumentAsync"/>, with a type chosen beforehand (the "+" menu); the dialog starts with it.</summary>
    public Task CreateDocumentAsync(DocumentKind? kind = null) => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { CanCreateDocumentIn: true } node)
        {
            return; // nothing chosen, or a node that holds no documents of its own (the "Projects" node, an "Out" view)
        }

        var folder = node.Path;

        // The dialog asks for the title, the type and the text (the type decides the template); the folder is where the person already is.
        var destination = DestinationText(folder);
        string? error = null;
        string? typedTitle = null, typedContent = null;
        while (true)
        {
            var item = new NewItemViewModel(session, folder, destination, error, kind);
            await item.InitializeAsync();
            item.Title = typedTitle ?? string.Empty;
            item.Content = typedContent ?? string.Empty;
            if (await _dialogs.AskNewItemAsync(item) is not { } answer)
            {
                return;
            }

            // Nothing typed at all makes a document with the name of the kind of thing ("New document").
            var title = answer.Title.Length == 0 && answer.Content.Length == 0
                ? Loc.T("main.newDocument")
                : answer.Title.Length > 0 ? Clean(answer.Title) : SuggestTitle(answer.Content);
            try
            {
                var template = await KindTemplateResolver.ResolveAsync(session.Templates, answer.Kind, folder);
                var document = await ServiceOf(session).CreateAsync(folder, title, template, answer.Content, kind: answer.Kind);
                await ShowAsync(folder, document.RelativePath, showDocumentFolder: true);
                return;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                // Back to the dialog with what was typed, and the reason.
                error = ex is ArgumentException ? Loc.T("save.invalidFolder") : Loc.F("save.failed", ex.Message);
                typedTitle = answer.Title;
                typedContent = answer.Content;
            }
        }
    });

    /// <summary>"Projects › Alpha › Documents": Projects, then the folders as the tree names them.</summary>
    private string DestinationText(string folderPath)
    {
        var names = new List<string> { Loc.T("common.projects") };
        var prefix = string.Empty;
        foreach (var segment in folderPath.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            prefix = prefix.Length == 0 ? segment : prefix + "/" + segment;
            names.Add(FindNode(_tree.FocusRoots.Concat(_tree.Roots), prefix)?.Title ?? segment);
        }

        return string.Join(" › ", names);
    }

    private static FolderNode? FindNode(IEnumerable<FolderNode> nodes, string path)
    {
        foreach (var node in nodes)
        {
            if (node.Path.Equals(path, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }

            if (FindNode(node.Children, path) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Locks the AI (MCP) focus on the chosen project: the assistant then sees that project and cannot change which one.</summary>
    [RelayCommand]
    public Task SetFocusAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is { IsProject: true, IsDisabled: false } project && session.Focus is { } focus)
        {
            await focus.SetAsync(project.Path);
            _tree.ExpandProject(project.Path);
            await ShowAsync(project.Path);
        }
    });

    [RelayCommand]
    public Task RemoveFocusAsync() => RunAsync(async session =>
    {
        if (session.Focus is { } focus)
        {
            await focus.SetAsync(null);
            await ShowAsync(_tree.SelectedNode?.Key);
        }
    });

    /// <summary>Narrows the focus to the chosen folder or topic: the assistant then sees only that part of the project.</summary>
    [RelayCommand]
    public Task NarrowFocusAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { ShowSetScope: true } node || session.Focus is not { } focus)
        {
            return;
        }

        await focus.SetScopeAsync(node.Path, FocusKind.Folder);

        await ShowAsync(node.Path);
    });

    /// <summary>Widens the narrowed focus back to the whole project.</summary>
    [RelayCommand]
    public Task WidenFocusAsync() => RunAsync(async session =>
    {
        if (session.Focus is { } focus)
        {
            await focus.SetScopeAsync(null, FocusKind.Folder);
            await ShowAsync(_tree.SelectedNode?.Key);
        }
    });

    /// <summary>The chosen document becomes what the focus is narrowed to; chosen again, the focus is widened back to the project.</summary>
    [RelayCommand]
    public Task NarrowFocusToDocumentAsync() => RunAsync(async session =>
    {
        if (_list.SelectedItem is not { IsBin: false } item || session.Focus is not { } focus)
        {
            return;
        }

        await focus.SetScopeAsync(item.IsMcpScope ? null : item.Path, FocusKind.Document);
        await ShowAsync(_tree.SelectedNode?.Key, item.Path);
    });

    // ---- Folders ---------------------------------------------------------------------------------------------------

    [RelayCommand]
    public Task RenameFolderAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { CanRename: true } folder)
        {
            return;
        }

        var current = folder.Path[(folder.Path.LastIndexOf('/') + 1)..];
        if (await _dialogs.PromptAsync(Loc.T("main.renameFolder"), Loc.T("main.newFolderName"), current) is not { } input
            || Clean(input) is not { Length: > 0 } name || name == current)
        {
            return;
        }

        if (!await PrepareAsync(path => IsAtOrBelow(path, folder.Path)))
        {
            return;
        }

        var newPath = folder.IsExternal
            ? await RenameExternalProjectAsync(session, folder.Path, name)
            : await FoldersOf(session).RenameAsync(folder.Path, name);
        await FocusFollowsAsync(session, folder.Path, newPath);
        await ShowAsync(newPath);
    });

    [RelayCommand]
    public Task MoveFolderAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { CanMove: true } folder)
        {
            return;
        }

        // The same picker as in the Windows app: the rail on the left, the folders of the chosen entry on the right.
        var parent = ParentOf(folder.Path);
        var target = await ChooseDestinationAsync(
            session, Loc.F("move.folderLabel", folder.Title), FolderDestination.Of(parent), movingFolder: FolderDestination.Of(folder.Path));
        if (target is null)
        {
            return;
        }

        if (PathEquals(target.FolderPath, parent) || !await ConfirmHistoryLossAsync(session, folder.Path, target.FolderPath)
                                                  || !await PrepareAsync(path => IsAtOrBelow(path, folder.Path)))
        {
            return;
        }

        var newPath = await session.ProjectFolders.MoveAsync(folder.Path, target.FolderPath);
        await session.History.TransferAfterMoveAsync(folder.Path, newPath);
        await FocusFollowsAsync(session, folder.Path, newPath);
        await ShowAsync(newPath);
    });

    [RelayCommand]
    public Task DeleteFolderAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { CanDelete: true } folder)
        {
            return;
        }

        var count = await CountDocumentsAsync(session, folder.Path);
        var contents = count == 0 ? string.Empty : Loc.F("main.folderContainsDocuments", count);
        if (!await _dialogs.ConfirmAsync(Loc.T("main.deleteFolderTitle"), Loc.F("main.deleteFolderBody", folder.Title, contents))
            || !await PrepareAsync(path => IsAtOrBelow(path, folder.Path)))
        {
            return;
        }

        // A folder inside a project: its documents go to the project's bin one by one when the project has one.
        if (!folder.IsProject && await session.Bin.IsEnabledAsync(folder.Path + "/"))
        {
            await session.Bin.TrashFolderAsync(folder.Path);
        }

        await FoldersOf(session).DeleteAsync(folder.Path, deleteContents: true);
        await FocusDeletedAsync(session, folder.Path);

        await ShowAsync(ParentOf(folder.Path) is { Length: > 0 } parent ? parent : null);
    });

    // ---- Documents -------------------------------------------------------------------------------------------------

    [RelayCommand]
    public Task RenameDocumentAsync() => RunAsync(async session =>
    {
        if (_list.SelectedItem is not { IsBin: false } item)
        {
            return;
        }

        if (await _dialogs.PromptAsync(Loc.T("main.renameDocument"), Loc.T("main.newDocumentTitle"), item.Title) is not { } input
            || Clean(input) is not { Length: > 0 } title || title == item.Title)
        {
            return;
        }

        if (!await PrepareAsync(path => PathEquals(path, item.Path)))
        {
            return;
        }

        var renamed = await ServiceOf(session).RenameAsync(item.Path, title);
        await ShowAsync(_tree.SelectedNode?.Key, renamed.RelativePath);
    });

    /// <summary>The documents the list has chosen (not the deleted ones): all of them with Ctrl or Shift, else the one.</summary>
    private List<DocumentItem> ChosenDocuments()
    {
        var items = _list.SelectedItems.Where(i => !i.IsBin).ToList();
        if (items.Count == 0 && _list.SelectedItem is { IsBin: false } single)
        {
            items.Add(single);
        }

        return items;
    }

    private readonly HandOffSuggestions _handOffSuggestions = new();

    /// <summary>
    /// Sets the status of the chosen documents. One document goes through the editor, as before. Several are changed here:
    /// Out asks for the hand-off once and gives it to all of them. A hand-off or other header fields are otherwise kept.
    /// </summary>
    [RelayCommand]
    public Task SetStatusOfChosenAsync(StatusOption? option) => RunAsync(async session =>
    {
        var items = ChosenDocuments();
        if (option is null || items.Count == 0)
        {
            return;
        }

        if (items.Count == 1)
        {
            // Out for a document that is already out does what the Edit button of its hand-off does.
            if (option.Status == DocumentStatus.Out && _editor.IsOut)
            {
                await _editor.EditHandOffCommand.ExecuteAsync(null);
            }
            else
            {
                _editor.SetStatusCommand.Execute(option);
            }

            return;
        }

        HandOff? handOff = null;
        if (option.Status == DocumentStatus.Out)
        {
            var project = ProjectStatuses.ProjectOf(items[0].FolderPath) ?? string.Empty;
            _handOffSuggestions.Use(session.Paths.Root);
            string[] fixedPurposes = [Loc.T("handOff.purpose.review"), Loc.T("handOff.purpose.development"), Loc.T("handOff.purpose.documentation")];
            var used = _handOffSuggestions.Purposes(project);
            var purposes = used.Concat(fixedPurposes.Where(p => !used.Contains(p, StringComparer.CurrentCultureIgnoreCase)));
            var dialog = new HandOffViewModel(null, purposes, _handOffSuggestions.Places(), _dialogs);
            if (await _dialogs.AskHandOffAsync(dialog) is not { } answer)
            {
                return;
            }

            _handOffSuggestions.Record(project, answer.HandOff);
            handOff = answer.HandOff;
        }

        // The text of the document open in the editor is saved first, so the reload does not lose it.
        if (_editor.IsDirty && _editor.OpenedDocument?.RelativePath is { } open && items.Any(i => PathEquals(i.Path, open))
            && !await _editor.TrySaveAsync())
        {
            return;
        }

        var keep = _list.SelectedItem?.Path;
        foreach (var item in items)
        {
            if (handOff is not null)
            {
                await session.ProjectDocumentService.HandOffAsync(item.Path, handOff);
            }
            else
            {
                await session.ProjectDocumentService.SetStatusAsync(item.Path, option.Status);
            }
        }

        await ShowAsync(_tree.SelectedNode?.Key, keep);
    });

    [RelayCommand]
    public Task MoveDocumentAsync() => RunAsync(async session =>
    {
        var items = ChosenDocuments();
        if (items.Count == 0)
        {
            return;
        }

        var label = items.Count == 1 ? Loc.F("move.documentLabel", items[0].Title) : Loc.F("move.documentsLabel", items.Count);
        var target = await ChooseDestinationAsync(session, label, FolderDestination.Of(items[0].FolderPath));
        if (target is null)
        {
            return;
        }

        var moving = items.Where(i => !PathEquals(target.FolderPath, i.FolderPath)).ToList();
        if (moving.Count == 0)
        {
            return;
        }

        foreach (var item in moving)
        {
            if (!await ConfirmHistoryLossAsync(session, item.Path, target.FolderPath))
            {
                return;
            }
        }

        if (!await PrepareAsync(path => moving.Any(i => PathEquals(path, i.Path))))
        {
            return;
        }

        string? last = null;
        foreach (var item in moving)
        {
            var moved = await ServiceOf(session).MoveAsync(item.Path, target.FolderPath);
            await session.History.TransferAfterMoveAsync(item.Path, moved.RelativePath!);
            last = moved.RelativePath;
        }

        await ShowAsync(target.FolderPath, moving.Count == 1 ? last : null, showDocumentFolder: moving.Count == 1);
    });

    /// <summary>
    /// Opens the selected document in a window of its own. Unsaved text of the same document in the main editor is saved first,
    /// so the two editors never hold different versions of one file.
    /// </summary>
    [RelayCommand]
    public async Task OpenInWindowAsync()
    {
        if (_list.SelectedItem is not { IsBin: false } item)
        {
            return;
        }

        if (_editor.IsDirty && string.Equals(_editor.OpenedDocument?.RelativePath, item.Path, StringComparison.OrdinalIgnoreCase)
            && !await _editor.TrySaveAsync())
        {
            return; // the editor shows why it was not saved
        }

        _windows.Open(item.Path);
    }

    public string ExportLabel { get; } = Loc.T("export.action");

    private readonly DocumentExporter _exporter = new();

    /// <summary>
    /// Exports the selected document as a file (Markdown, Markdown with its fields or HTML) to a folder the person chooses. Unsaved
    /// text of the same document in the main editor is saved first, so the file has what is on screen.
    /// </summary>
    [RelayCommand]
    public Task ExportDocumentAsync() => RunAsync(async session =>
    {
        var items = ChosenDocuments();
        if (items.Count == 0)
        {
            return;
        }

        if (_editor.IsDirty && _editor.OpenedDocument?.RelativePath is { } open && items.Any(i => PathEquals(i.Path, open))
            && !await _editor.TrySaveAsync())
        {
            return; // the editor shows why it was not saved
        }

        // One choice of format and folder for all the chosen documents; each becomes a file of its own.
        if (await _dialogs.AskExportAsync(new ExportViewModel(_dialogs)) is not { } target)
        {
            return;
        }

        var all = (await session.ProjectDocuments.LoadAllAsync()).Documents;
        var exported = new List<string>();
        foreach (var item in items)
        {
            if (all.FirstOrDefault(d => string.Equals(d.RelativePath, item.Path, StringComparison.OrdinalIgnoreCase)) is not { } document)
            {
                continue;
            }

            var text = document.Content;
            if (target.Format == ExportFormat.MarkdownFile)
            {
                // Exactly as it is stored on disk (with the header)
                var file = FileOf(session, item.Path);
                if (!File.Exists(file))
                {
                    continue;
                }

                text = await File.ReadAllTextAsync(file);
            }

            try
            {
                exported.Add(Path.GetFileName(await _exporter.ExportAsync(document.Title, text, target)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await _dialogs.ShowErrorAsync(Loc.F("handOff.exportFailed", document.Title));
            }
        }

        if (exported.Count == 0)
        {
            return;
        }

        var message = exported.Count == 1 ? Loc.F("handOff.exported", exported[0]) : Loc.F("export.manyDone", exported.Count);
        if (_editor.HasDocument)
        {
            _editor.Notice = message;
        }
        else
        {
            await _dialogs.ShowInfoAsync(Loc.T("export.title"), message);
        }
    });

    [RelayCommand]
    public Task DeleteDocumentAsync() => RunAsync(async session =>
    {
        if (_list.SelectedItem is { IsBin: true })
        {
            await DeleteBinItemAsync(); // in the recycle bin the same key deletes for good
            return;
        }

        var items = ChosenDocuments();
        if (items.Count == 0)
        {
            return;
        }

        var toBin = await session.Bin.IsEnabledAsync(items[0].Path);
        var title = Loc.T("main.deleteDocumentTitle");
        string body;
        if (items.Count == 1)
        {
            body = toBin ? Loc.F("content.deleteToBinBody", items[0].Title) : Loc.F("main.deleteDocumentBody", items[0].Title);
        }
        else
        {
            body = toBin ? Loc.F("content.deleteManyToBinBody", items.Count) : Loc.F("main.deleteDocumentsBody", items.Count);
        }

        if (!await _dialogs.ConfirmAsync(title, body) || !await PrepareAsync(path => items.Any(i => PathEquals(path, i.Path))))
        {
            return;
        }

        foreach (var item in items)
        {
            await DeleteProjectDocumentAsync(session, item.Path);
        }

        await ShowAsync(_tree.SelectedNode?.Key);
    });

    // ---- The recycle bin ---------------------------------------------------------------------------------------------

    /// <summary>Puts the chosen deleted document back where it was (a taken place gets the suffix "(restored)").</summary>
    [RelayCommand]
    public Task RestoreBinItemAsync() => RunAsync(async session =>
    {
        if (_list.SelectedItem is not { Bin: { } bin })
        {
            return;
        }

        var restored = await session.Bin.RestoreAsync(bin);
        var slash = restored.LastIndexOf('/');
        await ShowAsync(slash < 0 ? bin.Project : restored[..slash], restored);
    });

    /// <summary>Deletes the chosen deleted document for good (with its history), after asking.</summary>
    [RelayCommand]
    public Task DeleteBinItemAsync() => RunAsync(async session =>
    {
        if (_list.SelectedItem is not { Bin: { } bin }
            || !await _dialogs.ConfirmAsync(Loc.T("bin.deleteTitle"), Loc.F("bin.deleteConfirm", 1)))
        {
            return;
        }

        await session.Bin.DeletePermanentlyAsync(bin);
        await ShowBinOrProjectAsync(session, bin.Project);
    });

    /// <summary>Deletes everything in the bin of the chosen project for good, after asking.</summary>
    [RelayCommand]
    public Task EmptyBinAsync() => RunAsync(async session =>
    {
        if (_tree.SelectedNode is not { IsBin: true } node)
        {
            return;
        }

        var count = session.Bin.Count(node.Path);
        if (count == 0 || !await _dialogs.ConfirmAsync(Loc.T("bin.emptyTitle"), Loc.F("bin.emptyConfirm", count)))
        {
            return;
        }

        await session.Bin.EmptyAsync(node.Path);
        await ShowBinOrProjectAsync(session, node.Path);
    });

    public string EmptyBinLabel { get; } = Loc.T("bin.empty");

    /// <summary>Back in the bin of the project while it still holds something, otherwise in the project (its node goes away with the last item).</summary>
    private async Task ShowBinOrProjectAsync(WorkspaceSession session, string project)
    {
        await _tree.RefreshAsync();
        var bin = _tree.AllNodes().FirstOrDefault(node => node.IsBin && node.Path.Equals(project, StringComparison.OrdinalIgnoreCase));
        await ShowAsync(bin?.Key ?? project);
    }

    /// <summary>Deletes a project document: into the bin of its project when that is on, otherwise for good together with its versions.</summary>
    private static async Task DeleteProjectDocumentAsync(WorkspaceSession session, string path)
    {
        if (await session.Bin.IsEnabledAsync(path))
        {
            await session.Bin.TrashAsync(path);
            return;
        }

        var id = await session.ProjectDocuments.LoadAsync(path) is { } document ? DocumentId.Get(document) : null;
        await session.ProjectDocumentService.DeleteAsync(path);
        if (id is not null && session.History.ProjectFolderOf(path) is { } folder)
        {
            await session.History.DeleteVersionsOfAsync(folder, id);
        }
    }

    // ---- Shared ----------------------------------------------------------------------------------------------------

    private async Task RunAsync(Func<WorkspaceSession, Task> action)
    {
        if (_workspace.Current is not { } session)
        {
            return;
        }

        try
        {
            await action(session);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
                                       or DocumentConflictException or DocumentFormatException)
        {
            await _dialogs.ShowErrorAsync(ex.Message);
            await ShowAsync(_tree.SelectedNode?.Key); // what is on disk may have changed halfway
        }
    }

    private IDocumentFolderService FoldersOf(WorkspaceSession session) => session.ProjectFolders;

    private DocumentService ServiceOf(WorkspaceSession session) => session.ProjectDocumentService;

    private IDocumentRepository RepositoryOf(WorkspaceSession session) => session.ProjectDocuments;

    private static string Clean(string text) => text.Trim();

    private const int MaxSuggestedTitleLength = 80;

    /// <summary>The first non-empty line of the text, shortened; used when the user gives no title.</summary>
    private static string SuggestTitle(string text)
    {
        var firstLine = text.ReplaceLineEndings("\n")
            .Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0);

        if (firstLine is null)
        {
            return string.Empty;
        }
        return firstLine.Length > MaxSuggestedTitleLength ? firstLine[..MaxSuggestedTitleLength].TrimEnd() : firstLine;
    }

    private static string ParentOf(string path) => path.Contains('/') ? path[..path.LastIndexOf('/')] : string.Empty;

    private static bool PathEquals(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsAtOrBelow(string path, string folder) =>
        PathEquals(path, folder) || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Before something is done to the documents under <paramref name="affected"/>: when the open document (in the main editor or in
    /// an editor window) is one of them and has unsaved changes, asks once to save them (false when the person declines or saving
    /// fails); then closes them, so nothing writes to a path that is about to change.
    /// </summary>
    private async Task<bool> PrepareAsync(Func<string, bool> affected)
    {
        var mainAffected = _editor.HasDocument && _editor.OpenedDocument?.RelativePath is { } open && affected(open);
        var mainDirty = mainAffected && _editor.IsDirty;
        if ((mainDirty || _windows.HasUnsaved(affected))
            && (!await _dialogs.ConfirmAsync(Loc.T("content.unsavedTitle"), Loc.T("content.unsavedBody")) || (mainDirty && !await _editor.TrySaveAsync())))
        {
            return false;
        }

        if (!await _windows.SaveAndCloseAsync(affected))
        {
            return false;
        }

        if (mainAffected)
        {
            _list.SelectedItem = null;
            await _editor.OpenAsync(null);
        }

        return true;
    }

    /// <summary>Reads the tree and the list again; chooses the folder (when given and present) and the document.</summary>
    private async Task ShowAsync(string? folderPath, string? documentPath = null, bool showDocumentFolder = false)
    {
        await _tree.RefreshAsync();
        if (folderPath is not null)
        {
            // A folder lists only its own documents (a project node none): a document made or moved is shown where it lies ("General" or its folder).
            if (showDocumentFolder && documentPath is not null)
            {
                _tree.SelectDocumentFolder(documentPath.Contains('/') ? documentPath[..documentPath.LastIndexOf('/')] : folderPath);
            }
            else
            {
                _tree.Select(folderPath);
            }
        }

        await _list.RefreshAsync();
        if (documentPath is not null)
        {
            _list.SelectedItem = _list.Items.FirstOrDefault(item => PathEquals(item.Path, documentPath));
        }
    }

    /// <summary>
    /// Asks where something goes with the destination picker of the Windows app (the rail and its folders, with the rules about what
    /// can go where); null when the person cancels.
    /// </summary>
    private async Task<FolderDestination?> ChooseDestinationAsync(
        WorkspaceSession session, string summary, FolderDestination initial, FolderDestination? movingFolder = null)
    {
        var picker = new DestinationPickerViewModel(session, summary, initial, movingFolder);
        await picker.InitializeAsync();
        return await _dialogs.ChooseDestinationAsync(picker);
    }

    /// <summary>Moving into a project that keeps no history loses the versions: asks first. True when there is nothing to lose or the person agrees.</summary>
    private async Task<bool> ConfirmHistoryLossAsync(WorkspaceSession session, string oldPath, string targetFolder)
    {
        var lost = await session.History.VersionsLostOnMoveAsync(oldPath, targetFolder);
        return lost == 0 || await _dialogs.ConfirmAsync(Loc.T("history.moveTitle"), Loc.F("history.moveBody", lost));
    }

    private async Task<int> CountDocumentsAsync(WorkspaceSession session, string folderPath)
    {
        var all = await RepositoryOf(session).LoadAllAsync();
        return all.Documents.Count(document => IsAtOrBelow(document.FolderPath, folderPath));
    }

    /// <summary>
    /// Renames a project from elsewhere: only the name it is used under changes, never its folder. What remembers the old name (the
    /// recycle bin items, the default templates of its folders) follows; the caller moves the AI focus. Returns the new name.
    /// </summary>
    private static async Task<string> RenameExternalProjectAsync(WorkspaceSession session, string oldName, string newName)
    {
        await ProjectRegistry.RenameAsync(session.Paths, oldName, newName);
        await session.Bin.RenameProjectAsync(oldName, newName);
        await session.TemplateAssignments.MoveAsync(oldName, newName);

        // A name in the properties that still follows the project name follows the rename; a name the user chose stays.
        var info = await session.ProjectInfos.GetAsync(newName);
        if (info.Name.Equals(oldName, StringComparison.OrdinalIgnoreCase))
        {
            await session.ProjectInfos.SetAsync(newName, info with { Name = newName });
        }

        return newName;
    }

    private static async Task FocusFollowsAsync(WorkspaceSession session, string oldPath, string newPath)
    {
        if (session.Focus is { } focus)
        {
            await focus.LoadAsync();
            await focus.RenamedAsync(oldPath, newPath); // the MCP lock (or its narrowing) follows the folder
        }
    }

    private static async Task FocusDeletedAsync(WorkspaceSession session, string path)
    {
        if (session.Focus is { } focus)
        {
            await focus.LoadAsync();
            await focus.DeletedAsync(path);
        }
    }
}
