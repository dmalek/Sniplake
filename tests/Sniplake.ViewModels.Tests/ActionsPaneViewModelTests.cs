using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;
using Sniplake.ViewModels.Projects;
using Sniplake.ViewModels.ActionsPage;
using Sniplake.ViewModels.Templates;

namespace Sniplake.ViewModels.Tests;

public sealed class ActionsPaneViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-act-" + Guid.NewGuid().ToString("N"));
    private readonly Dialogs _dialogs = new();

    public void Dispose() => TempFolder.Delete(_temp);

    private sealed class Dialogs : IDialogService
    {
        public Queue<string?> Prompts { get; } = new();
        public bool ConfirmAnswer { get; set; } = true;
        public List<string> Errors { get; } = [];

        public Task<string?> PromptAsync(string title, string prompt, string initialText = "") => Task.FromResult(Prompts.Dequeue());
        public Task<bool> ConfirmAsync(string title, string message) => Task.FromResult(ConfirmAnswer);
        public Task<FolderDestination?> ChooseDestinationAsync(DestinationPickerViewModel picker) => Task.FromResult<FolderDestination?>(null);
        public Task<NewItemAnswer?> AskNewItemAsync(NewItemViewModel item) => Task.FromResult<NewItemAnswer?>(null);
        public Task ShowInfoAsync(string title, string message) => Task.CompletedTask;
        public Task<bool?> ConfirmOrCancelAsync(string title, string message) => Task.FromResult<bool?>(null);
        public Task<ProjectInfo?> EditProjectAsync(ProjectInfo initial, bool isNew) => Task.FromResult<ProjectInfo?>(null);
        public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);
        public Task<KindAppearanceEdit?> EditKindAsync(DocumentKind kind, ProjectInfo info, string kindName) => Task.FromResult<KindAppearanceEdit?>(null);
        public Task<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?> ChooseStatusMovesAsync(
            IReadOnlyList<StatusInUse> affected, IReadOnlyList<DocumentStatus> targets) =>
            Task.FromResult<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?>(null);

        public Task<bool> EditSettingsAsync(Sniplake.ViewModels.Settings.SettingsViewModel settings) => Task.FromResult(false);

        public Task ShowErrorAsync(string message)
        {
            Errors.Add(message);
            return Task.CompletedTask;
        }
    }

    private async Task<(ActionsPaneViewModel Pane, NavigationPaneViewModel Navigation, FolderTreePaneViewModel Tree, string Root)> CreateAsync()
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);
        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        var context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), root));
        var navigation = new NavigationPaneViewModel();
        var tree = new FolderTreePaneViewModel(context, navigation);
        var pane = new ActionsPaneViewModel(context, navigation, [tree], _dialogs);
        await context.LoadAsync();
        return (pane, navigation, tree, root);
    }

    private static void WriteAction(string root, string relative, string text)
    {
        var path = Path.Combine(root, "actions", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public async Task Choosing_the_section_shows_the_page_and_lists_the_actions_and_leaving_brings_the_panes_back()
    {
        var (pane, navigation, tree, root) = await CreateAsync();
        WriteAction(root, "Review/check.md", "---\n_title: Check\n---\nCheck the text.\n");
        Assert.False(pane.IsVisible);

        navigation.Select(MainSection.Actions);
        await WaitAsync(() => pane.Actions.Count > 0);

        Assert.True(pane.IsVisible);
        Assert.False(tree.IsVisible);
        Assert.Contains(pane.Actions, a => a.Title == "Check" && a.Path == "Review/check.md");

        navigation.Select(MainSection.Projects);

        Assert.False(pane.IsVisible);
        Assert.True(tree.IsVisible);
    }

    [Fact]
    public async Task An_action_is_edited_as_text_and_saved()
    {
        var (pane, _, _, root) = await CreateAsync();
        WriteAction(root, "a.md", "---\n_title: A\n---\nDo it.\n");
        await pane.LoadAsync();
        pane.Selected = pane.Actions.First();
        await WaitAsync(() => pane.Text.Length > 0);
        Assert.False(pane.IsDirty);

        pane.Text += "\nextra line";
        Assert.True(pane.IsDirty);
        await pane.SaveCommand.ExecuteAsync(null);

        Assert.False(pane.IsDirty);
        Assert.Contains("extra line", await File.ReadAllTextAsync(Path.Combine(root, "actions", "a.md")));
    }

    [Fact]
    public async Task The_header_is_not_shown_and_stays_as_it_was_when_the_text_is_saved()
    {
        var (pane, _, _, root) = await CreateAsync();
        var header = "---\n_title: A\n_tags: [actions]\n---\n\n";
        WriteAction(root, "a.md", header + "Do it.\n");
        await pane.LoadAsync();
        pane.Selected = pane.Actions[0];
        await WaitAsync(() => pane.Text.Length > 0);

        Assert.Equal("Do it.\n", pane.Text);
        Assert.Equal("Do it.\n", pane.Editor.LoadedText);

        pane.Text = "Do it now.\n";
        await pane.SaveCommand.ExecuteAsync(null);

        Assert.Equal(header + "Do it now.\n", await File.ReadAllTextAsync(Path.Combine(root, "actions", "a.md")));
        Assert.False(pane.IsDirty);
    }

    [Fact]
    public async Task New_rename_and_delete_go_through_the_action_service()
    {
        var (pane, _, _, root) = await CreateAsync();
        await pane.LoadAsync();

        _dialogs.Prompts.Enqueue("Sazetak");
        await pane.NewCommand.ExecuteAsync(null);
        Assert.Equal("Sazetak", pane.Selected?.Title);
        Assert.True(File.Exists(Path.Combine(root, "actions", pane.Selected!.Path)));

        _dialogs.Prompts.Enqueue("Pregled");
        await pane.RenameCommand.ExecuteAsync(null);
        Assert.Equal("Pregled", pane.Selected?.Title);
        Assert.True(File.Exists(Path.Combine(root, "actions", pane.Selected!.Path)));

        var path = pane.Selected!.Path;
        await pane.DeleteCommand.ExecuteAsync(null);
        Assert.Null(pane.Selected);
        Assert.False(File.Exists(Path.Combine(root, "actions", path)));
    }

    [Fact]
    public async Task Another_action_is_not_opened_over_unsaved_changes_unless_the_person_agrees()
    {
        var (pane, _, _, root) = await CreateAsync();
        WriteAction(root, "a.md", "---\n_title: A\n---\nOne.\n");
        WriteAction(root, "b.md", "---\n_title: B\n---\nTwo.\n");
        await pane.LoadAsync();
        pane.Selected = pane.Actions[0];
        await WaitAsync(() => pane.Text.Length > 0);
        var edited = pane.Selected!;
        pane.Text += "\nunsaved";
        _dialogs.ConfirmAnswer = false;

        pane.Selected = pane.Actions.First(a => a != edited);
        await WaitAsync(() => pane.Selected == edited);

        Assert.Equal(edited, pane.Selected);
        Assert.Contains("unsaved", pane.Text);
    }

    [Fact]
    public async Task Moving_between_the_Templates_and_Actions_pages_leaves_the_other_panes_as_they_were()
    {
        var (_, navigation, tree, _) = await CreateAsync();
        var context = new WorkspaceContext(new WorkspaceLoader(new SettingsService(Path.Combine(_temp, "config2", "settings.json")), new RootFolderService(), Path.Combine(_temp, "Sniplake")));
        var templates = new TemplatesPaneViewModel(context, navigation, [tree], _dialogs);
        var actions = new ActionsPaneViewModel(context, navigation, [tree], _dialogs);

        navigation.Select(MainSection.Templates);
        navigation.Select(MainSection.Actions);
        Assert.False(tree.IsVisible);
        Assert.True(actions.IsVisible);
        Assert.False(templates.IsVisible);

        navigation.Select(MainSection.Templates);
        Assert.True(templates.IsVisible);
        Assert.False(actions.IsVisible);

        navigation.Select(MainSection.Projects);
        Assert.True(tree.IsVisible);
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        Assert.True(condition());
    }
}
