using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Projects;
using Sniplake.ViewModels.Actions;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Tests;

public sealed class ContentCommandsTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-cc-" + Guid.NewGuid().ToString("N"));
    private string _root = null!;
    private readonly ScriptedDialogs _dialogs = new();
    private WorkspaceContext _context = null!;
    private NavigationPaneViewModel _navigation = null!;
    private FolderTreePaneViewModel _tree = null!;
    private DocumentListPaneViewModel _list = null!;
    private DocumentEditorViewModel _editor = null!;
    private ContentCommands _commands = null!;
    private readonly RecordingWindows _windows = new();

    private sealed class RecordingWindows : IEditorWindowService
    {
        public List<string> Opened { get; } = [];

        public List<string> Dirty { get; } = [];

        public List<string> Closed { get; } = [];

        public void Open(string path) => Opened.Add(path);

        public void OpenVersion(string title, string markdown)
        {
        }

        public bool HasUnsaved(Func<string, bool> affected) => Dirty.Any(affected);

        public Task<bool> SaveAndCloseAsync(Func<string, bool> affected)
        {
            Closed.AddRange(Opened.Where(affected));
            Dirty.RemoveAll(path => affected(path));
            return Task.FromResult(true);
        }
    }

    public void Dispose() => TempFolder.Delete(_temp);

    private sealed class ScriptedDialogs : IDialogService
    {
        public Queue<string?> Prompts { get; } = new();
        public bool ConfirmAnswer { get; set; } = true;
        public List<string> Confirms { get; } = [];
        public List<string> Errors { get; } = [];

        public Task<string?> PromptAsync(string title, string prompt, string initialText = "") => Task.FromResult(Prompts.Dequeue());

        public Task<bool> ConfirmAsync(string title, string message)
        {
            Confirms.Add(message);
            return Task.FromResult(ConfirmAnswer);
        }

        /// <summary>What the person does in the destination picker: the folder to choose.</summary>
        public string? ChoosePath { get; set; }
        public List<DestinationPickerViewModel> Pickers { get; } = [];
        public DestinationProblem? LastProblem { get; private set; }
        public List<string> Infos { get; } = [];

        public Task<FolderDestination?> ChooseDestinationAsync(DestinationPickerViewModel picker)
        {
            Pickers.Add(picker);
            if (ChoosePath is not null)
            {
                picker.Select(ChoosePath);
            }

            LastProblem = picker.Problem;
            return Task.FromResult(picker.CanAccept ? picker.Destination : null);
        }

        public Queue<NewItemAnswer?> NewItems { get; } = new();
        public List<NewItemViewModel> NewItemDialogs { get; } = [];

        public Task<NewItemAnswer?> AskNewItemAsync(NewItemViewModel item)
        {
            NewItemDialogs.Add(item);
            return Task.FromResult(NewItems.Dequeue());
        }

        public Task ShowInfoAsync(string title, string message)
        {
            Infos.Add(message);
            return Task.CompletedTask;
        }

        /// <summary>What the person does in the project properties: it works on the real view model; null = the dialog is cancelled.</summary>
        public Action<ProjectPropertiesViewModel>? EditProject { get; set; }

        public bool? ThreeWayAnswer { get; set; }
        public List<string> ThreeWayQuestions { get; } = [];
        public int ProjectDialogs { get; private set; }
        public IReadOnlyDictionary<DocumentStatus, DocumentStatus?>? StatusMoves { get; set; }
        public List<StatusInUse> StatusesAsked { get; } = [];

        public Task<bool?> ConfirmOrCancelAsync(string title, string message)
        {
            ThreeWayQuestions.Add(message);
            return Task.FromResult(ThreeWayAnswer);
        }

        public Task<ProjectInfo?> EditProjectAsync(ProjectInfo initial, bool isNew)
        {
            ProjectDialogs++;
            if (EditProject is null)
            {
                return Task.FromResult<ProjectInfo?>(null);
            }

            var viewModel = new ProjectPropertiesViewModel(initial, isNew);
            EditProject(viewModel);
            return Task.FromResult<ProjectInfo?>(viewModel.Build());
        }

        /// <summary>The folder the person picks in the folder dialog; null = cancelled.</summary>
        public string? PickedFolder { get; set; }

        public Task<string?> PickFolderAsync(string title) => Task.FromResult(PickedFolder);

        public Task<KindAppearanceEdit?> EditKindAsync(DocumentKind kind, ProjectInfo info, string kindName) =>
            Task.FromResult<KindAppearanceEdit?>(null);

        public Task<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?> ChooseStatusMovesAsync(
            IReadOnlyList<StatusInUse> affected, IReadOnlyList<DocumentStatus> targets)
        {
            StatusesAsked.AddRange(affected);
            return Task.FromResult(StatusMoves);
        }

        public Task<bool> EditSettingsAsync(Sniplake.ViewModels.Settings.SettingsViewModel settings) => Task.FromResult(false);

        /// <summary>What the person does in the maintenance dialog: works on the real view model and returns true for Clean up; null = cancelled.</summary>
        public Func<MaintenanceViewModel, bool>? Maintenance { get; set; }

        public Task<bool> AskMaintenanceAsync(MaintenanceViewModel maintenance) => Task.FromResult(Maintenance?.Invoke(maintenance) ?? false);

        public List<(string Title, string Text)> CopyTexts { get; } = [];

        public Task ShowCopyTextAsync(string title, string description, string text)
        {
            CopyTexts.Add((title, text));
            return Task.CompletedTask;
        }

        public Task ShowErrorAsync(string message)
        {
            Errors.Add(message);
            return Task.CompletedTask;
        }
    }

    private async Task SetUpAsync()
    {
        _root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(_root);
        var alpha = Path.Combine(_root, "projects", "Alpha");
        Directory.CreateDirectory(Path.Combine(alpha, "notes", "sub"));
        Directory.CreateDirectory(Path.Combine(alpha, "notes", "other"));
        await ProjectInfoFile.WriteAsync(alpha, new ProjectInfo("Alpha", Kinds: new() { ["note"] = new() }));
        File.WriteAllText(Path.Combine(alpha, "notes", "one.md"), "---\n_id: doc-one\n_title: One\n---\ntext");

        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        _context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), _root));
        _navigation = new NavigationPaneViewModel();
        _tree = new FolderTreePaneViewModel(_context, _navigation);
        _list = new DocumentListPaneViewModel(_context, _navigation, _tree);
        _editor = new EditorPaneViewModel(_context, _list).Editor;
        _commands = new ContentCommands(_context, _navigation, _tree, _list, _editor, _dialogs, _windows);
        await _context.LoadAsync();
        await _tree.RefreshAsync();
    }

    private async Task SelectFolderAsync(string path)
    {
        _tree.Select(path);
        await _list.RefreshAsync();
    }

    /// <summary>The editor opens the chosen document in the background; waits (briefly) until it shows the title.</summary>
    private async Task WaitForTitleAsync(string title)
    {
        for (var i = 0; i < 100 && _editor.DocumentTitle != title; i++)
        {
            await Task.Delay(20);
        }

        Assert.Equal(title, _editor.DocumentTitle);
    }

    private string Projects(params string[] parts) => Path.Combine([_root, "projects", .. parts]);

    [Fact]
    public async Task The_actions_menu_follows_the_folders_of_the_actions_folder()
    {
        await SetUpAsync();
        Directory.CreateDirectory(Path.Combine(_root, "actions", "Review"));
        File.WriteAllText(Path.Combine(_root, "actions", "improve.md"), "---\n_title: Improve\n---\nMake it better.\n");
        File.WriteAllText(Path.Combine(_root, "actions", "Review", "check.md"), "---\n_title: Check\n---\nCheck it.\n");
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single(i => i.Title == "One");

        var menu = await _commands.Actions.LoadAsync();

        Assert.NotNull(menu.Catalog);
        Assert.Equal(["Improve"], menu.Catalog.Actions.Select(a => a.Title));
        Assert.Equal(["Review"], menu.Catalog.Folders.Select(f => f.Name));
        Assert.Equal(["Check"], menu.Catalog.Folders[0].Actions.Select(a => a.Title));
    }

    [Fact]
    public async Task The_actions_menu_is_empty_without_a_document_and_explains_when_there_are_no_actions()
    {
        await SetUpAsync();
        Assert.Null((await _commands.Actions.LoadAsync()).Reason);

        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single(i => i.Title == "One");
        foreach (var file in Directory.GetFiles(Path.Combine(_root, "actions")))
        {
            File.Delete(file);
        }

        var menu = await _commands.Actions.LoadAsync();

        Assert.Null(menu.Catalog);
        Assert.NotNull(menu.Reason);
    }

    [Fact]
    public async Task Choosing_an_action_shows_its_prompt_for_the_chosen_document()
    {
        await SetUpAsync();
        File.WriteAllText(Path.Combine(_root, "actions", "improve.md"), "---\n_title: Improve\n---\nMake it better.\n");
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single(i => i.Title == "One");
        var action = (await _commands.Actions.LoadAsync()).Catalog!.Actions.Single();

        await _commands.Actions.RunAsync(action);

        var (title, text) = Assert.Single(_dialogs.CopyTexts);
        Assert.Contains("Improve", title);
        Assert.Contains("\"One\"", text);
        Assert.Contains("\"Alpha\"", text);
        Assert.Contains("\"Improve\"", text);
        Assert.DoesNotContain("Make it better.", text); // the assistant reads the action itself
    }

    [Fact]
    public async Task A_new_project_gets_the_usual_kinds_without_folders_and_is_shown_in_the_tree()
    {
        await SetUpAsync();
        _dialogs.EditProject = vm => vm.Name = "Beta";

        await _commands.NewRootAsync();

        var info = await ProjectInfoFile.ReadAsync(Projects("Beta"));
        Assert.True(ProjectKinds.IsEnabled(info, DocumentKind.Note));
        Assert.True(ProjectKinds.IsEnabled(info, DocumentKind.Plan));
        Assert.True(ProjectKinds.IsEnabled(info, DocumentKind.Summary));
        Assert.False(Directory.Exists(Projects("Beta", "plans"))); // a type is not a folder
        Assert.Equal("Beta", _tree.SelectedNode?.Path);
        Assert.Contains(_tree.Roots[0].Children, node => node.Path == "Beta");
    }

    [Fact]
    public async Task An_existing_folder_becomes_a_project_where_it_is_and_can_be_taken_out_again()
    {
        await SetUpAsync();
        var outside = Path.Combine(_temp, "elsewhere", "Erp");
        Directory.CreateDirectory(Path.Combine(outside, "plans"));
        File.WriteAllText(Path.Combine(outside, "plans", "p.md"), "---\n_title: Plan\n---\ntext");
        _dialogs.PickedFolder = outside;
        _dialogs.Prompts.Enqueue("ERP");

        await _commands.AddExistingProjectAsync();

        var node = Assert.Single(_tree.Roots[0].Children, n => n.Path == "ERP");
        Assert.True(node.IsExternal);
        Assert.False(node.CanDelete);
        Assert.True(node.CanRename);
        Assert.True(node.ShowRemoveFromWorkspace);
        Assert.Contains(node.Children, n => n.Path == "ERP/plans");
        Assert.False(Directory.Exists(Projects("ERP")));
        Assert.Equal(outside, Assert.Single(_context.Current!.Paths.Locations.External).Path);
        Assert.Equal("ERP", Assert.Single(await WorkspaceMarker.ReadProjectsAsync(_root)).Name);

        _tree.Select("ERP");
        await _commands.RemoveFromWorkspaceAsync();

        Assert.DoesNotContain(_tree.Roots[0].Children, n => n.Path == "ERP");
        Assert.True(File.Exists(Path.Combine(outside, "plans", "p.md")));
        Assert.Empty(await WorkspaceMarker.ReadProjectsAsync(_root));
    }

    [Fact]
    public async Task A_project_from_elsewhere_is_renamed_by_name_only_and_its_folder_stays()
    {
        await SetUpAsync();
        var outside = Path.Combine(_temp, "elsewhere", "Erp");
        Directory.CreateDirectory(Path.Combine(outside, "plans"));
        File.WriteAllText(Path.Combine(outside, "plans", "p.md"), "---\n_title: Plan\n---\ntext");
        _dialogs.PickedFolder = outside;
        _dialogs.Prompts.Enqueue("ERP");
        await _commands.AddExistingProjectAsync();
        var data = Assert.Single(_context.Current!.Paths.Locations.External).DataFolder;

        _tree.Select("ERP");
        _dialogs.Prompts.Enqueue("Finance");
        await _commands.RenameFolderAsync();

        Assert.DoesNotContain(_tree.Roots[0].Children, n => n.Path == "ERP");
        Assert.Contains(_tree.Roots[0].Children, n => n.Path == "Finance/plans" || n.Path == "Finance");
        var project = Assert.Single(_context.Current!.Paths.Locations.External);
        Assert.Equal(("Finance", outside, data), (project.Name, project.Path, project.DataFolder));
        Assert.True(File.Exists(Path.Combine(outside, "plans", "p.md")));
        Assert.Equal("Finance", Assert.Single(await WorkspaceMarker.ReadProjectsAsync(_root)).Name);
    }

    [Fact]
    public async Task A_folder_inside_the_workspace_or_a_taken_name_is_refused_and_nothing_is_registered()
    {
        await SetUpAsync();
        _dialogs.PickedFolder = Projects("Alpha");
        _dialogs.Prompts.Enqueue("Other");
        await _commands.AddExistingProjectAsync();

        var outside = Path.Combine(_temp, "elsewhere", "Erp");
        Directory.CreateDirectory(outside);
        _dialogs.PickedFolder = outside;
        _dialogs.Prompts.Enqueue("alpha");
        await _commands.AddExistingProjectAsync();

        Assert.Equal(2, _dialogs.Errors.Count);
        Assert.Empty(_context.Current!.Paths.Locations.External);
    }

    [Fact]
    public async Task Cancelling_the_folder_dialog_adds_nothing()
    {
        await SetUpAsync();

        await _commands.AddExistingProjectAsync();

        Assert.Empty(_context.Current!.Paths.Locations.External);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task A_new_project_takes_its_description_statuses_and_switches_from_the_dialog()
    {
        await SetUpAsync();
        _dialogs.EditProject = vm =>
        {
            vm.Name = "Beta";
            vm.Description = "  The second one  ";
            vm.History = false;
            vm.RecycleBin = false;
            vm.Statuses.Single(s => s.Status == DocumentStatus.Draft).IsOn = true;
        };

        await _commands.NewRootAsync();

        var info = await _context.Current!.ProjectInfos.GetAsync("Beta");
        Assert.Equal("The second one", info.Description);
        Assert.False(info.HistoryEnabled);
        Assert.False(info.RecycleBinEnabled);
        Assert.Contains(DocumentStatus.Draft, ProjectStatuses.EnabledOf(info));
    }

    [Fact]
    public async Task Cancelling_the_new_project_dialog_creates_nothing()
    {
        await SetUpAsync();

        await _commands.NewRootAsync();

        Assert.Equal(1, _dialogs.ProjectDialogs);
        Assert.False(Directory.Exists(Projects("Beta")));
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Project_properties_rename_the_project_folder_and_keep_it_chosen()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha");
        _dialogs.EditProject = vm =>
        {
            vm.Name = "Gamma";
            vm.Description = "Renamed";
        };

        await _commands.ProjectPropertiesAsync();

        Assert.False(Directory.Exists(Projects("Alpha")));
        Assert.True(File.Exists(Projects("Gamma", "notes", "one.md")));
        Assert.Equal("Gamma", _tree.SelectedNode?.Path);
        Assert.Equal("Renamed", (await _context.Current!.ProjectInfos.GetAsync("Gamma")).Description);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Project_properties_turn_a_document_type_on_without_creating_a_folder()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha");
        _dialogs.EditProject = vm => vm.SetEnabledKinds([DocumentKind.Note, DocumentKind.Plan]);

        await _commands.ProjectPropertiesAsync();

        Assert.True(ProjectKinds.IsEnabled(await ProjectInfoFile.ReadAsync(Projects("Alpha")), DocumentKind.Plan));
        Assert.False(Directory.Exists(Projects("Alpha", "plans")));
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Project_properties_without_a_change_touch_nothing_and_ask_nothing()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha");
        var before = File.ReadAllText(Projects("Alpha", ".sniplake-project.json"));
        _dialogs.EditProject = _ => { };

        await _commands.ProjectPropertiesAsync();

        Assert.Equal(before, File.ReadAllText(Projects("Alpha", ".sniplake-project.json")));
        Assert.Empty(_dialogs.StatusesAsked);
        Assert.Empty(_dialogs.ThreeWayQuestions);
    }

    [Fact]
    public async Task Turning_a_status_off_moves_the_documents_that_still_have_it()
    {
        await SetUpAsync(); // one.md has no status field: it is a draft
        await SelectFolderAsync("Alpha");
        _dialogs.EditProject = vm => vm.Statuses.Single(s => s.Status == DocumentStatus.Draft).IsOn = false;
        _dialogs.StatusMoves = new Dictionary<DocumentStatus, DocumentStatus?> { [DocumentStatus.Draft] = DocumentStatus.Editing };

        await _commands.ProjectPropertiesAsync();

        Assert.Equal([new StatusInUse(DocumentStatus.Draft, 1)], _dialogs.StatusesAsked);
        var info = await _context.Current!.ProjectInfos.GetAsync("Alpha");
        Assert.DoesNotContain(DocumentStatus.Draft, ProjectStatuses.EnabledOf(info));
        var document = await _context.Current.ProjectDocuments.LoadAsync("Alpha/notes/one.md");
        Assert.Equal(DocumentStatus.Editing, DocumentStatusField.Get(document!));
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Cancelling_the_question_about_a_status_being_turned_off_changes_nothing()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha");
        _dialogs.EditProject = vm =>
        {
            vm.Name = "Gamma";
            vm.Statuses.Single(s => s.Status == DocumentStatus.Draft).IsOn = false;
        };
        _dialogs.StatusMoves = null; // cancelled

        await _commands.ProjectPropertiesAsync();

        Assert.True(File.Exists(Projects("Alpha", "notes", "one.md")));
        Assert.False(Directory.Exists(Projects("Gamma")));
        Assert.Contains(DocumentStatus.Draft, ProjectStatuses.EnabledOf(await _context.Current!.ProjectInfos.GetAsync("Alpha")));
    }

    [Fact]
    public async Task Project_properties_are_only_for_a_project()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _dialogs.EditProject = vm => vm.Name = "Nope";

        await _commands.ProjectPropertiesAsync();

        Assert.Equal(0, _dialogs.ProjectDialogs);
    }

    [Fact]
    public async Task A_new_document_in_a_project_goes_into_the_project_itself_and_opens_in_the_editor()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha");
        _dialogs.NewItems.Enqueue(new NewItemAnswer("Second", null, string.Empty));

        await _commands.NewDocumentAsync();

        Assert.True(File.Exists(Projects("Alpha", "second.md")));
        Assert.Equal("Alpha/second.md", _list.SelectedItem?.Path);
        Assert.Equal(FolderNodeKind.Unsorted, _tree.SelectedNode?.Kind); // the project itself lists nothing: the document is under "General"
        Assert.Equal("Alpha", _tree.SelectedNode?.Path);
        await WaitForTitleAsync("Second");
    }

    [Fact]
    public async Task A_new_document_gets_the_chosen_type_and_the_template_of_that_type()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _dialogs.NewItems.Enqueue(new NewItemAnswer("Roadmap", DocumentKind.Plan, string.Empty));

        await _commands.NewDocumentAsync();

        var file = Projects("Alpha", "notes", "roadmap.md");
        Assert.True(File.Exists(file));
        var document = await _context.Current!.ProjectDocuments.LoadAsync("Alpha/notes/roadmap.md");
        Assert.Equal(DocumentKind.Plan, DocumentKindField.Get(document!));
    }

    [Fact]
    public async Task The_plus_menu_preselects_the_chosen_type()
    {
        await SetUpAsync();
        await ProjectInfoFile.WriteAsync(Projects("Alpha"), new ProjectInfo("Alpha", Kinds: new() { ["note"] = new(), ["plan"] = new() }));
        await SelectFolderAsync("Alpha/notes");
        _dialogs.NewItems.Enqueue(null);

        var kinds = await _list.NewKindsAsync();
        await _commands.CreateDocumentAsync(DocumentKind.Plan);

        Assert.Equal([DocumentKind.Note, DocumentKind.Plan], kinds.Select(k => k.Kind));
        var dialog = _dialogs.NewItemDialogs.Single();
        Assert.Equal(DocumentKind.Plan, dialog.SelectedKind?.Kind);
    }

    [Fact]
    public async Task The_new_document_dialog_says_where_it_goes_and_offers_the_types_of_the_project_without_a_template()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _dialogs.NewItems.Enqueue(null);

        await _commands.NewDocumentAsync();

        var dialog = _dialogs.NewItemDialogs.Single();
        Assert.EndsWith("Alpha › Notes", dialog.DestinationText.Replace("Projects › ", string.Empty), StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(dialog.Kinds);
        Assert.Equal(dialog.Kinds[0], dialog.SelectedKind); // the first type of the project is chosen
        Assert.False(File.Exists(Projects("Alpha", "notes", "new-document.md"))); // cancelled: nothing is made
    }

    [Fact]
    public async Task The_template_of_the_chosen_type_shows_the_document_it_would_make_with_the_title_filled_in()
    {
        await SetUpAsync();
        File.WriteAllText(Path.Combine(_root, "templates", "plan.md"), "---\n_name: Plan\n---\n# {{title}}\n\n## Goal\n\n{{content}}\n");
        await ProjectInfoFile.WriteAsync(Projects("Alpha"), new ProjectInfo("Alpha", Kinds: new() { ["note"] = new(), ["plan"] = new() }));
        var dialog = new NewItemViewModel(_context.Current!, "Alpha/notes", "Alpha › notes");
        await dialog.InitializeAsync();

        Assert.Equal(string.Empty, dialog.PreviewMarkdown); // the default template only holds the text
        dialog.SelectedKind = dialog.Kinds.Single(k => k.Kind == DocumentKind.Plan);
        await Task.Delay(200);
        dialog.Title = "Roadmap";

        Assert.True(dialog.ShowStructuredMessage);
        Assert.Contains("# Roadmap", dialog.PreviewMarkdown);
        Assert.Contains("## Goal", dialog.PreviewMarkdown);
    }

    [Fact]
    public async Task A_new_document_without_a_title_or_text_is_named_after_what_it_is_and_the_text_is_kept()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _dialogs.NewItems.Enqueue(new NewItemAnswer(string.Empty, null, string.Empty));
        _dialogs.NewItems.Enqueue(new NewItemAnswer(string.Empty, null, "First line\nrest"));

        await _commands.NewDocumentAsync();
        await _commands.NewDocumentAsync();

        Assert.Equal(3, Directory.GetFiles(Projects("Alpha", "notes"), "*.md").Length);
        Assert.Contains(Directory.GetFiles(Projects("Alpha", "notes")), file => File.ReadAllText(file).Contains("rest"));
        Assert.Contains(Directory.GetFiles(Projects("Alpha", "notes")), file => File.ReadAllText(file).Contains("First line"));
    }

    private FolderNode Project() => _tree.AllNodes().Single(node => node.IsProject && node.Path == "Alpha");

    [Fact]
    public async Task The_ai_focus_locks_a_project_narrows_to_a_folder_or_topic_and_widens_again()
    {
        await SetUpAsync();
        _tree.Select("Alpha");
        Assert.True(_tree.SelectedNode!.ShowSetFocus);
        Assert.False(_tree.SelectedNode.ShowRemoveFocus);

        await _commands.SetFocusAsync();
        Assert.Equal("Alpha", _context.Current!.Focus!.Current);
        Assert.True(Project().IsMcpFocus);
        Assert.True(_tree.SelectedNode!.ShowRemoveFocus);

        _tree.Select("Alpha/notes/sub");
        Assert.True(_tree.SelectedNode!.ShowSetScope);
        await _commands.NarrowFocusAsync();
        Assert.Equal("notes/sub", _context.Current.Focus.Scope);
        Assert.True(_tree.SelectedNode!.IsMcpScope && _tree.SelectedNode.ShowFocusMark && _tree.SelectedNode.ShowRemoveScope);
        Assert.True(Project().HasMcpScope);

        await _commands.WidenFocusAsync();
        Assert.Equal(string.Empty, _context.Current.Focus.Scope);
        Assert.False(Project().HasMcpScope);

        _tree.Select("Alpha");
        await _commands.RemoveFocusAsync();
        Assert.Equal(string.Empty, _context.Current.Focus.Current);
    }

    [Fact]
    public async Task The_locked_project_is_shown_on_its_own_above_the_other_projects()
    {
        await SetUpAsync();
        Directory.CreateDirectory(Projects("Beta", "notes"));
        await ProjectInfoFile.WriteAsync(Projects("Beta"), new ProjectInfo("Beta", Kinds: new() { ["note"] = new() }));
        await _tree.RefreshAsync();
        Assert.Empty(_tree.FocusRoots);
        Assert.Equal(["Alpha", "Beta"], _tree.Roots[0].Children.Select(node => node.Title));

        _tree.Select("Beta");
        await _commands.SetFocusAsync();

        Assert.Equal(["Beta"], _tree.FocusRoots.Select(node => node.Title));
        Assert.True(_tree.HasFocusRoot);
        Assert.Equal(["Alpha"], _tree.Roots[0].Children.Select(node => node.Title)); // the rest, under "Other projects"
        Assert.Equal("Beta", _tree.SelectedNode!.Path); // the chosen project stays chosen, now in the focus tree

        await _commands.RemoveFocusAsync();
        Assert.Empty(_tree.FocusRoots);
        Assert.Equal(["Alpha", "Beta"], _tree.Roots[0].Children.Select(node => node.Title));
    }

    [Fact]
    public async Task Narrowing_to_a_document_marks_it_and_choosing_it_again_widens_the_focus()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();
        Assert.True(_list.ShowNarrowToDocument);

        await _commands.NarrowFocusToDocumentAsync();
        Assert.Equal("Alpha", _context.Current!.Focus!.Current); // narrowing locks the project too
        Assert.Equal(FocusKind.Document, _context.Current.Focus.Kind);
        Assert.True(_list.Items.Single(i => i.Title == "One").IsMcpScope);

        _list.SelectedItem = _list.Items.Single(i => i.Title == "One");
        Assert.True(_list.ShowWidenDocument);
        await _commands.NarrowFocusToDocumentAsync();
        Assert.Null(_context.Current.Focus.Kind);
        Assert.False(_list.Items.Single(i => i.Title == "One").IsMcpScope);
    }

    [Fact]
    public async Task Renaming_a_document_renames_the_file_and_opens_it_again_under_the_new_name()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();
        _dialogs.Prompts.Enqueue("Renamed");

        await _commands.RenameDocumentAsync();

        Assert.False(File.Exists(Projects("Alpha", "notes", "one.md")));
        Assert.True(File.Exists(Projects("Alpha", "notes", "renamed.md")));
        Assert.Equal("Alpha/notes/renamed.md", _list.SelectedItem?.Path);
        await WaitForTitleAsync("Renamed");
    }

    [Fact]
    public async Task Open_in_window_saves_the_same_document_of_the_main_editor_first()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();
        await _editor.OpenAsync(_list.SelectedItem);
        _editor.Text = "changed";

        await _commands.OpenInWindowAsync();

        Assert.False(_editor.IsDirty);
        Assert.Contains("changed", File.ReadAllText(Projects("Alpha", "notes", "one.md")));
        Assert.Equal(["Alpha/notes/one.md"], _windows.Opened);
    }

    [Fact]
    public async Task Renaming_a_document_open_in_a_window_closes_the_window_first()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();
        await _commands.OpenInWindowAsync();
        _dialogs.Prompts.Enqueue("Renamed");

        await _commands.RenameDocumentAsync();

        Assert.Equal(["Alpha/notes/one.md"], _windows.Closed);
        Assert.Empty(_dialogs.Confirms); // nothing unsaved: no question
    }

    [Fact]
    public async Task Unsaved_text_in_a_window_is_asked_about_and_declining_leaves_the_document_as_it_was()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();
        await _commands.OpenInWindowAsync();
        _windows.Dirty.Add("Alpha/notes/one.md");
        _dialogs.Prompts.Enqueue("Renamed");
        _dialogs.ConfirmAnswer = false;

        await _commands.RenameDocumentAsync();

        Assert.Single(_dialogs.Confirms);
        Assert.Empty(_windows.Closed);
        Assert.True(File.Exists(Projects("Alpha", "notes", "one.md")));
    }

    [Fact]
    public async Task Open_in_window_does_nothing_without_a_selected_document()
    {
        await SetUpAsync();

        await _commands.OpenInWindowAsync();

        Assert.Empty(_windows.Opened);
    }

    [Fact]
    public async Task Unsaved_changes_are_asked_about_and_declining_leaves_everything_as_it_was()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();
        await _editor.OpenAsync(_list.SelectedItem);
        _editor.Text = "changed";
        _dialogs.Prompts.Enqueue("Renamed");
        _dialogs.ConfirmAnswer = false;

        await _commands.RenameDocumentAsync();

        Assert.Single(_dialogs.Confirms);
        Assert.True(File.Exists(Projects("Alpha", "notes", "one.md")));
        Assert.Equal("changed", _editor.Text);
        Assert.True(_editor.IsDirty);

        _dialogs.ConfirmAnswer = true;
        _dialogs.Prompts.Enqueue("Renamed");
        await _commands.RenameDocumentAsync();

        Assert.Contains("changed", File.ReadAllText(Projects("Alpha", "notes", "renamed.md"))); // saved first, then renamed
    }

    [Fact]
    public async Task Moving_a_document_puts_it_in_the_chosen_folder_and_chooses_that_folder()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();
        _dialogs.ChoosePath = "Alpha/notes/sub";

        await _commands.MoveDocumentAsync();

        Assert.True(File.Exists(Projects("Alpha", "notes", "sub", "one.md")));
        Assert.Equal("Alpha/notes/sub/one.md", _list.SelectedItem?.Path);
    }

    [Fact]
    public async Task A_document_cannot_be_moved_to_the_top_of_the_projects_but_can_go_into_a_project_itself()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();

        _dialogs.ChoosePath = string.Empty; // the "Projects" node
        await _commands.MoveDocumentAsync();
        Assert.Equal(DestinationProblem.ProjectNeeded, _dialogs.LastProblem);

        Assert.True(File.Exists(Projects("Alpha", "notes", "one.md"))); // nothing was moved

        _dialogs.ChoosePath = "Alpha"; // the project itself
        await _commands.MoveDocumentAsync();

        Assert.True(File.Exists(Projects("Alpha", "one.md")));
    }

    [Fact]
    public async Task The_destination_picker_starts_in_the_area_and_folder_of_what_is_moved()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();

        await _commands.MoveDocumentAsync();

        var picker = _dialogs.Pickers.Single();
        Assert.Single(picker.Entries);
        Assert.Equal(new FolderDestination("Alpha/notes"), picker.Destination);
        Assert.Contains("One", picker.Summary);
    }

    [Fact]
    public async Task Deleting_a_project_document_moves_it_to_the_bin_after_confirming()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();
        await _editor.OpenAsync(_list.SelectedItem);

        _dialogs.ConfirmAnswer = false;
        await _commands.DeleteDocumentAsync();
        Assert.True(File.Exists(Projects("Alpha", "notes", "one.md")));

        _dialogs.ConfirmAnswer = true;
        await _commands.DeleteDocumentAsync();

        Assert.False(File.Exists(Projects("Alpha", "notes", "one.md")));
        Assert.Equal(1, _context.Current!.Bin.Count("Alpha"));
        Assert.False(_editor.HasDocument);
        Assert.Empty(_list.Items);
    }

    [Fact]
    public async Task The_recycle_bin_node_lists_deleted_documents_and_restores_or_deletes_them()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        _list.SelectedItem = _list.Items.Single();
        await _commands.DeleteDocumentAsync();
        Assert.Equal(1, _context.Current!.Bin.Count("Alpha"));

        var bin = _tree.AllNodes().Single(node => node.IsBin);
        Assert.Equal(1, bin.DocumentCount);
        Assert.False(bin.CanDelete || bin.CanRename || bin.CanMove || bin.CanCreateDocumentIn);

        _tree.SelectedNode = bin;
        await _list.RefreshAsync();
        var deleted = Assert.Single(_list.Items);
        Assert.True(deleted.IsBin);

        // Restoring puts it back where it was, and the bin node goes away with its last item.
        _list.SelectedItem = deleted;
        await _commands.RestoreBinItemAsync();
        Assert.True(File.Exists(Projects("Alpha", "notes", "one.md")));
        Assert.Equal(0, _context.Current!.Bin.Count("Alpha"));
        Assert.DoesNotContain(_tree.AllNodes(), node => node.IsBin);

        // Deleting for good, and emptying, ask first.
        _list.SelectedItem = _list.Items.First(item => !item.IsBin);
        await _commands.DeleteDocumentAsync();
        _tree.SelectedNode = _tree.AllNodes().Single(node => node.IsBin);
        await _list.RefreshAsync();
        _dialogs.ConfirmAnswer = false;
        await _commands.EmptyBinAsync();
        Assert.Equal(1, _context.Current!.Bin.Count("Alpha"));
        _dialogs.ConfirmAnswer = true;
        await _commands.EmptyBinAsync();
        Assert.Equal(0, _context.Current!.Bin.Count("Alpha"));
        Assert.DoesNotContain(_tree.AllNodes(), node => node.IsBin);
    }

    [Fact]
    public async Task Project_maintenance_moves_the_ticked_obsolete_documents_to_the_bin_and_leaves_the_rest()
    {
        await SetUpAsync();
        File.WriteAllText(Path.Combine(_root, "projects", "Alpha", "notes", "old.md"), "---\n_id: doc-old\n_title: Old\n_status: obsolete\n---\ntext");
        _tree.Select("Alpha");
        MaintenanceViewModel? shown = null;
        _dialogs.Maintenance = vm =>
        {
            shown = vm;
            Assert.Empty(vm.Rows[0].Items); // a fresh file is younger than the default number of days
            vm.Rows[0].Days = 0;
            return true;
        };

        await _commands.ProjectMaintenanceAsync();

        Assert.NotNull(shown);
        Assert.Equal("Moved to the Recycle Bin: 1. Deleted for good: 0. Skipped (changed meanwhile): 0. Failed: 0.", _dialogs.Infos.Single());
        Assert.Equal(1, _context.Current!.Bin.Count("Alpha"));
        Assert.False(File.Exists(Projects("Alpha", "notes", "old.md")));
        Assert.True(File.Exists(Projects("Alpha", "notes", "one.md"))); // a draft is never offered
        Assert.Single(_dialogs.Confirms);
        Assert.Single(_dialogs.Infos);
    }

    [Fact]
    public async Task Project_maintenance_removes_nothing_when_cancelled_or_not_confirmed()
    {
        await SetUpAsync();
        File.WriteAllText(Path.Combine(_root, "projects", "Alpha", "notes", "old.md"), "---\n_id: doc-old\n_title: Old\n_status: obsolete\n---\ntext");
        _tree.Select("Alpha");
        _dialogs.Maintenance = vm =>
        {
            vm.Rows[0].Days = 0;
            return false;
        };
        await _commands.ProjectMaintenanceAsync();

        _dialogs.Maintenance = vm =>
        {
            vm.Rows[0].Days = 0;
            return true;
        };
        _dialogs.ConfirmAnswer = false;
        await _commands.ProjectMaintenanceAsync();

        Assert.True(File.Exists(Projects("Alpha", "notes", "old.md")));
        Assert.Equal(0, _context.Current!.Bin.Count("Alpha"));
    }

    [Fact]
    public async Task Renaming_and_deleting_a_folder_follow_on_disk_and_in_the_tree()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes/sub");
        _dialogs.Prompts.Enqueue("renamed");

        await _commands.RenameFolderAsync();

        Assert.True(Directory.Exists(Projects("Alpha", "notes", "renamed")));
        Assert.Equal("Alpha/notes/renamed", _tree.SelectedNode?.Path);

        await _commands.DeleteFolderAsync();

        Assert.False(Directory.Exists(Projects("Alpha", "notes", "renamed")));
        Assert.Equal("Alpha/notes", _tree.SelectedNode?.Path); // the folder above takes over
    }

    [Fact]
    public async Task Moving_a_folder_puts_it_in_the_chosen_folder_but_never_into_itself()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes/sub");

        _dialogs.ChoosePath = "Alpha/notes/sub";
        await _commands.MoveFolderAsync();
        Assert.Equal(DestinationProblem.InsideItself, _dialogs.LastProblem);
        Assert.True(Directory.Exists(Projects("Alpha", "notes", "sub")));

        _dialogs.ChoosePath = "Alpha/notes/other";
        await _commands.MoveFolderAsync();

        Assert.True(Directory.Exists(Projects("Alpha", "notes", "other", "sub")));
        Assert.Equal("Alpha/notes/other/sub", _tree.SelectedNode?.Path);
    }

    [Fact]
    public async Task Every_folder_of_a_project_can_be_renamed_moved_or_deleted_but_a_project_cannot_be_moved()
    {
        await SetUpAsync();
        await SelectFolderAsync("Alpha/notes");
        Assert.True(_tree.SelectedNode!.CanRename && _tree.SelectedNode.CanMove && _tree.SelectedNode.CanDelete);

        _tree.Select("Alpha");
        Assert.True(_tree.SelectedNode!.CanRename);
        Assert.False(_tree.SelectedNode.CanMove);
    }
}
