using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Navigation;
using Sniplake.ViewModels.Projects;
using Sniplake.ViewModels.SidePanel;

namespace Sniplake.ViewModels.Tests;

public sealed class SidePanelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-vm-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TempFolder.Delete(_temp);

    private WorkspaceContext _context = null!;

    private async Task<(DocumentEditorViewModel Editor, DocumentListPaneViewModel List)> CreateEditorAsync()
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);
        var project = Path.Combine(root, "projects", "Alpha");
        Directory.CreateDirectory(Path.Combine(project, "notes"));
        await ProjectInfoFile.WriteAsync(project, new ProjectInfo("Alpha", Kinds: new() { ["note"] = new() }));
        File.WriteAllText(Path.Combine(project, "notes", "one.md"),
            "---\n_id: doc-one\n_title: One\n_tags: [a, b]\n_createdBy: Ana\n_status: done\n---\n# Heading\ntext\n## Sub");

        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        var context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), root));
        _context = context;
        var navigation = new NavigationPaneViewModel();
        var tree = new FolderTreePaneViewModel(context, navigation);
        var list = new DocumentListPaneViewModel(context, navigation, tree);
        var editor = new EditorPaneViewModel(context, list).Editor;
        await context.LoadAsync();
        await tree.RefreshAsync();
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");
        await list.RefreshAsync();
        return (editor, list);
    }

    private sealed class Asking(bool answer) : IDialogService
    {
        public int Asked { get; private set; }
        public Task<bool> ConfirmAsync(string title, string message)
        {
            Asked++;
            return Task.FromResult(answer);
        }

        public Task<string?> PromptAsync(string title, string prompt, string initialText = "") => Task.FromResult<string?>(null);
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
        public Task ShowErrorAsync(string message) => Task.CompletedTask;
    }

    private sealed class RecordingVersionWindows : IEditorWindowService
    {
        public List<(string Title, string Markdown)> Versions { get; } = [];
        public void Open(string path) { }
        public void OpenVersion(string title, string markdown) => Versions.Add((title, markdown));
        public bool HasUnsaved(Func<string, bool> affected) => false;
        public Task<bool> SaveAndCloseAsync(Func<string, bool> affected) => Task.FromResult(true);
    }

    private sealed class FakeCard(string id) : SideCardViewModel(id, id, "info");

    [Fact]
    public void Choosing_a_card_opens_the_panel_and_choosing_it_again_closes_it()
    {
        var one = new FakeCard("one");
        var two = new FakeCard("two");
        var panel = new SidePanelPaneViewModel([one, two]);
        Assert.False(panel.IsVisible);

        panel.ToggleCommand.Execute(one);
        Assert.True(panel.IsVisible);
        Assert.Same(one, panel.ActiveCard);
        Assert.Equal("one", panel.Title);

        panel.ToggleCommand.Execute(two);
        Assert.Same(two, panel.ActiveCard);
        Assert.False(one.IsActive);

        panel.ToggleCommand.Execute(two);
        Assert.False(panel.IsVisible);
        Assert.Null(panel.ActiveCard);
    }

    [Fact]
    public void The_rail_toggles_the_cards_of_the_panel()
    {
        var card = new FakeCard("one");
        var panel = new SidePanelPaneViewModel([card]);
        var rail = new SideRailPaneViewModel(panel);

        rail.ToggleCommand.Execute(card);

        Assert.True(panel.IsVisible);
        Assert.False(rail.HasSplitter);
        Assert.Same(panel.Cards, rail.Cards);
    }

    [Fact]
    public async Task Properties_follow_the_open_document()
    {
        var (editor, list) = await CreateEditorAsync();
        var card = new PropertiesCardViewModel(editor);
        Assert.True(card.IsEmpty);

        await editor.OpenAsync(list.Items.Single());

        Assert.False(card.IsEmpty);
        var values = card.Rows.Select(row => row.Value).ToList();
        Assert.Contains("One", values);
        Assert.Contains("a, b", values);
        Assert.Contains("Ana", values);

        await editor.OpenAsync(null);
        Assert.True(card.IsEmpty);
    }

    [Fact]
    public async Task Outline_follows_the_text_and_choosing_a_heading_asks_the_editor_for_its_line()
    {
        var (editor, list) = await CreateEditorAsync();
        var card = new OutlineCardViewModel(editor);
        Assert.False(string.IsNullOrEmpty(card.EmptyText));

        await editor.OpenAsync(list.Items.Single());
        Assert.Equal(["Heading", "Sub"], card.Headings.Select(heading => heading.Text));
        Assert.Equal(string.Empty, card.EmptyText);

        editor.Text = "no headings now";
        Assert.Empty(card.Headings);
        Assert.False(string.IsNullOrEmpty(card.EmptyText));

        editor.Text = "# New\n## Deeper";
        var requested = 0;
        editor.GoToLineRequested += (_, line) => requested = line;
        card.GoToCommand.Execute(card.Headings[1]);
        Assert.Equal(2, requested);
    }

    [Fact]
    public async Task History_lists_versions_after_saves_and_restores_one_as_unsaved_only_after_a_yes()
    {
        var (editor, list) = await CreateEditorAsync();
        var card = new HistoryCardViewModel(_context, editor);
        Assert.False(string.IsNullOrEmpty(card.EmptyText)); // nothing open

        await editor.OpenAsync(list.Items.Single());
        await card.RefreshAsync();
        Assert.Empty(card.Rows);
        Assert.False(string.IsNullOrEmpty(card.EmptyText));

        editor.Text = "# Changed";
        Assert.True(await editor.TrySaveAsync());
        await card.RefreshAsync(); // also raised by the save itself; refreshing again is harmless
        Assert.NotEmpty(card.Rows);
        Assert.Equal(string.Empty, card.EmptyText);

        var diskBefore = File.ReadAllText(Directory.GetFiles(Path.Combine(_temp, "Sniplake", "projects", "Alpha", "notes"), "one.md").Single());
        var oldest = card.Rows.Last();

        // Without a yes nothing is restored.
        await card.RestoreVersionCommand.ExecuteAsync(oldest);
        Assert.Equal("# Changed", editor.Text);
        Assert.False(editor.IsDirty);

        var yes = new Asking(true);
        var confirming = new HistoryCardViewModel(_context, editor, dialogs: yes);
        await confirming.RefreshAsync();
        await confirming.RestoreVersionCommand.ExecuteAsync(confirming.Rows.Last());
        Assert.Equal(1, yes.Asked);
        Assert.Contains("# Heading", editor.Text);
        Assert.True(editor.IsDirty);
        var diskAfter = File.ReadAllText(Directory.GetFiles(Path.Combine(_temp, "Sniplake", "projects", "Alpha", "notes"), "one.md").Single());
        Assert.Equal(diskBefore, diskAfter); // restoring writes nothing until the person saves
    }

    [Fact]
    public async Task A_version_opens_rendered_in_a_window_of_its_own()
    {
        var (editor, list) = await CreateEditorAsync();
        var windows = new RecordingVersionWindows();
        var card = new HistoryCardViewModel(_context, editor, windows);
        await editor.OpenAsync(list.Items.Single());
        editor.Text = "# Changed";
        Assert.True(await editor.TrySaveAsync());
        await card.RefreshAsync();

        await card.OpenVersionCommand.ExecuteAsync(card.Rows.Last());

        var shown = Assert.Single(windows.Versions);
        Assert.Contains("# Heading", shown.Markdown);
        Assert.Contains(card.Rows.Last().When, shown.Title);
    }

    [Fact]
    public async Task History_says_so_when_the_project_has_it_turned_off()
    {
        var (editor, list) = await CreateEditorAsync();
        var project = Path.Combine(_temp, "Sniplake", "projects", "Alpha");
        await ProjectInfoFile.WriteAsync(project, new ProjectInfo("Alpha", Kinds: new() { ["note"] = new() }, History: false));
        var card = new HistoryCardViewModel(_context, editor);

        await editor.OpenAsync(list.Items.Single());
        await card.RefreshAsync();

        Assert.Empty(card.Rows);
        Assert.Equal(Sniplake.Core.Localization.Loc.T("historyPanel.off"), card.EmptyText);
    }
}
