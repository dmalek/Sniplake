using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Projects;
using Sniplake.ViewModels.Workspaces;

namespace Sniplake.ViewModels.Tests;

public sealed class WorkspacesViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-vm-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TempFolder.Delete(_temp);


    private sealed class ScriptedDialogs : IDialogService
    {
        public WorkspaceEditResult? Answer { get; set; }

        public Task<WorkspaceEditResult?> EditWorkspaceAsync(WorkspaceEditViewModel workspace) => Task.FromResult(Answer);

        public Task<string?> PromptAsync(string title, string prompt, string initialText = "") => Task.FromResult<string?>(null);

        public Task<bool> ConfirmAsync(string title, string message) => Task.FromResult(true);

        public Task<FolderDestination?> ChooseDestinationAsync(DestinationPickerViewModel picker) => Task.FromResult<FolderDestination?>(null);

        public Task ShowInfoAsync(string title, string message) => Task.CompletedTask;

        public Task<NewItemAnswer?> AskNewItemAsync(NewItemViewModel item) => Task.FromResult<NewItemAnswer?>(null);

        public Task<bool?> ConfirmOrCancelAsync(string title, string message) => Task.FromResult<bool?>(null);

        public Task<ProjectInfo?> EditProjectAsync(ProjectInfo initial, bool isNew) => Task.FromResult<ProjectInfo?>(null);

        public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);

        public Task<KindAppearanceEdit?> EditKindAsync(DocumentKind kind, ProjectInfo info, string kindName) => Task.FromResult<KindAppearanceEdit?>(null);

        public Task<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?> ChooseStatusMovesAsync(IReadOnlyList<StatusInUse> affected, IReadOnlyList<DocumentStatus> targets) =>
            Task.FromResult<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?>(null);

        public Task<bool> EditSettingsAsync(Settings.SettingsViewModel settings) => Task.FromResult(false);

        public Task ShowErrorAsync(string message) => Task.CompletedTask;
    }

    private async Task<(WorkspacesViewModel Workspaces, WorkspaceContext Context, SettingsService Service, ScriptedDialogs Dialogs)> CreateAsync()
    {
        var root = Path.Combine(_temp, "First");
        await new RootFolderService().EnsureStructureAsync(root);
        var service = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        var context = new WorkspaceContext(new WorkspaceLoader(service, new RootFolderService(), root));
        await context.LoadAsync();
        var dialogs = new ScriptedDialogs();
        var workspaces = new WorkspacesViewModel(service, new WorkspaceSwitcher(context, null, new NoEditorWindows()), dialogs);
        await workspaces.LoadAsync();
        return (workspaces, context, service, dialogs);
    }

    [Fact]
    public async Task A_new_workspace_gets_its_folder_and_is_listed_but_not_active()
    {
        var (workspaces, _, service, dialogs) = await CreateAsync();
        var path = Path.Combine(_temp, "Second");
        dialogs.Answer = new WorkspaceEditResult("Second", path, true, true, true, false, false);

        await workspaces.AddCommand.ExecuteAsync(null);

        Assert.True(Directory.Exists(Path.Combine(path, "projects")));
        Assert.Equal(["Default", "Second"], workspaces.Rows.Select(row => row.Name));
        Assert.Equal("Default", (await service.LoadAsync()).ActiveWorkspace);
        Assert.Equal("Second", workspaces.SelectedRow!.Name);
        Assert.True(workspaces.CanSwitch);
    }

    [Fact]
    public async Task Switching_loads_the_other_workspace_and_asks_the_window_to_close()
    {
        var (workspaces, context, service, dialogs) = await CreateAsync();
        dialogs.Answer = new WorkspaceEditResult("Second", Path.Combine(_temp, "Second"), true, true, true, false, false);
        await workspaces.AddCommand.ExecuteAsync(null);
        var closed = false;
        workspaces.CloseRequested += (_, _) => closed = true;

        await workspaces.SwitchCommand.ExecuteAsync(null);

        Assert.True(closed);
        Assert.Equal("Second", context.Current!.Workspace.Name);
        Assert.Equal("Second", (await service.LoadAsync()).ActiveWorkspace);
    }

    [Fact]
    public async Task The_active_workspace_cannot_be_removed_but_another_can()
    {
        var (workspaces, _, service, dialogs) = await CreateAsync();
        Assert.False(workspaces.CanRemove); // the only one, and active

        dialogs.Answer = new WorkspaceEditResult("Second", Path.Combine(_temp, "Second"), true, true, true, false, false);
        await workspaces.AddCommand.ExecuteAsync(null);
        Assert.True(workspaces.CanRemove);
        await workspaces.RemoveCommand.ExecuteAsync(null);

        Assert.Equal(["Default"], workspaces.Rows.Select(row => row.Name));
        Assert.Single((await service.LoadAsync()).Workspaces);
        Assert.True(Directory.Exists(Path.Combine(_temp, "Second"))); // the folder stays
    }
}
