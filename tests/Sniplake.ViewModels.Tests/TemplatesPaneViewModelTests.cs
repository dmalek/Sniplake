using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;
using Sniplake.ViewModels.Projects;
using Sniplake.ViewModels.Templates;

namespace Sniplake.ViewModels.Tests;

public sealed class TemplatesPaneViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-tpl-" + Guid.NewGuid().ToString("N"));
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

    private async Task<(TemplatesPaneViewModel Pane, NavigationPaneViewModel Navigation, FolderTreePaneViewModel Tree, string Root)> CreateAsync()
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);
        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        var context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), root));
        var navigation = new NavigationPaneViewModel();
        var tree = new FolderTreePaneViewModel(context, navigation);
        var pane = new TemplatesPaneViewModel(context, navigation, [tree], _dialogs);
        await context.LoadAsync();
        return (pane, navigation, tree, root);
    }

    [Fact]
    public async Task Choosing_the_section_shows_the_page_and_lists_the_templates_and_leaving_brings_the_panes_back()
    {
        var (pane, navigation, tree, _) = await CreateAsync();
        Assert.False(pane.IsVisible);

        navigation.Select(MainSection.Templates);
        await WaitAsync(() => pane.Templates.Count > 0);

        Assert.True(pane.IsVisible);
        Assert.False(tree.IsVisible);
        Assert.Contains(pane.Templates, t => t.Name == "Default");

        navigation.Select(MainSection.Projects);

        Assert.False(pane.IsVisible);
        Assert.True(tree.IsVisible);
    }

    [Fact]
    public async Task A_template_is_edited_as_text_and_saved()
    {
        var (pane, _, _, root) = await CreateAsync();
        await pane.LoadAsync();
        pane.Selected = pane.Templates.First(t => t.Name == "Default");
        await WaitAsync(() => pane.Text.Length > 0);
        Assert.False(pane.IsDirty);

        pane.Text += "\nextra line";
        Assert.True(pane.IsDirty);
        await pane.SaveCommand.ExecuteAsync(null);

        Assert.False(pane.IsDirty);
        Assert.Contains("extra line", await File.ReadAllTextAsync(Path.Combine(root, "templates", pane.Selected!.FileName)));
    }

    [Fact]
    public async Task The_header_is_not_shown_and_stays_as_it_was_when_the_text_is_saved()
    {
        var (pane, _, _, root) = await CreateAsync();
        await pane.LoadAsync();
        pane.Selected = pane.Templates.First(t => t.Name == "Default");
        await WaitAsync(() => pane.Text.Length > 0);
        var path = Path.Combine(root, "templates", pane.Selected!.FileName);
        var before = await File.ReadAllTextAsync(path);
        var (header, body) = RawHeader.Split(before);
        Assert.NotEmpty(header);

        Assert.Equal(body, pane.Text);
        Assert.DoesNotContain("_name:", pane.Text);

        pane.Text = body + "extra line\n";
        await pane.SaveCommand.ExecuteAsync(null);

        Assert.Equal(header + body + "extra line\n", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task New_rename_and_delete_go_through_the_template_service()
    {
        var (pane, _, _, root) = await CreateAsync();
        await pane.LoadAsync();

        _dialogs.Prompts.Enqueue("SQL upit");
        await pane.NewCommand.ExecuteAsync(null);
        Assert.Equal("SQL upit", pane.Selected?.Name);
        Assert.True(File.Exists(Path.Combine(root, "templates", pane.Selected!.FileName)));

        _dialogs.Prompts.Enqueue("Upit");
        await pane.RenameCommand.ExecuteAsync(null);
        Assert.Equal("Upit", pane.Selected?.Name);

        var file = pane.Selected!.FileName;
        await pane.DeleteCommand.ExecuteAsync(null);
        Assert.Null(pane.Selected);
        Assert.False(File.Exists(Path.Combine(root, "templates", file)));
    }

    [Fact]
    public async Task The_default_template_cannot_be_deleted_and_the_reason_is_shown()
    {
        var (pane, _, _, root) = await CreateAsync();
        await pane.LoadAsync();
        pane.Selected = pane.Templates.First(t => t.Name == "Default");

        await pane.DeleteCommand.ExecuteAsync(null);

        Assert.Single(_dialogs.Errors);
        Assert.True(File.Exists(Path.Combine(root, "templates", pane.Selected!.FileName)));
    }

    [Fact]
    public async Task Another_template_is_not_opened_over_unsaved_changes_unless_the_person_agrees()
    {
        var (pane, _, _, _) = await CreateAsync();
        _dialogs.Prompts.Enqueue("Drugi");
        await pane.LoadAsync();
        await pane.NewCommand.ExecuteAsync(null);
        var edited = pane.Selected!;
        pane.Text += "\nunsaved";
        _dialogs.ConfirmAnswer = false;

        pane.Selected = pane.Templates.First(t => t != edited);
        await WaitAsync(() => pane.Selected == edited);

        Assert.Equal(edited, pane.Selected);
        Assert.Contains("unsaved", pane.Text);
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
