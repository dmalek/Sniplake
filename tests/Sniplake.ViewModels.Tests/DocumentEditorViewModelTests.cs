using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Tests;

public sealed class DocumentEditorViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-vm-" + Guid.NewGuid().ToString("N"));
    private string _projectFolder = string.Empty;

    public void Dispose() => TempFolder.Delete(_temp);

    private string FileOf(string name) => Path.Combine(_projectFolder, "notes", name + ".md");

    private async Task<(DocumentEditorViewModel Editor, DocumentListPaneViewModel List)> CreateAsync()
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);
        _projectFolder = Path.Combine(root, "projects", "Alpha");
        Directory.CreateDirectory(Path.Combine(_projectFolder, "notes"));
        await ProjectInfoFile.WriteAsync(_projectFolder, new ProjectInfo("Alpha", Kinds: new() { ["note"] = new() }));
        File.WriteAllText(FileOf("one"), "---\n_title: One\n---\nFirst text");
        File.WriteAllText(FileOf("two"), "---\n_title: Two\n---\nSecond text");

        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        await settings.SaveAsync(new AppSettings { DocumentOpenMode = DocumentOpenMode.NotSet });
        var context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), root));
        var navigation = new NavigationPaneViewModel();
        var tree = new FolderTreePaneViewModel(context, navigation);
        var list = new DocumentListPaneViewModel(context, navigation, tree);
        var editor = new DocumentEditorViewModel(context);
        await context.LoadAsync();
        await tree.RefreshAsync();
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");
        await list.RefreshAsync();
        return (editor, list);
    }

    private static DocumentItem Item(DocumentListPaneViewModel list, string title) => list.Items.Single(item => item.Title == title);

    [Fact]
    public async Task Nothing_open_shows_a_hint()
    {
        var (editor, _) = await CreateAsync();

        Assert.False(editor.HasDocument);
        Assert.False(string.IsNullOrEmpty(editor.Message));
    }

    [Fact]
    public async Task Opening_a_document_shows_its_text_as_saved()
    {
        var (editor, list) = await CreateAsync();

        await editor.OpenAsync(Item(list, "One"));

        Assert.True(editor.HasDocument);
        Assert.Equal("One", editor.DocumentTitle);
        Assert.Equal("First text", editor.Text);
        Assert.Equal("First text", editor.LoadedText);
        Assert.False(editor.IsDirty);
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_save_in_another_editor_is_shown_in_the_editor_that_has_the_same_document_open()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        var context = (WorkspaceContext)typeof(DocumentEditorViewModel)
            .GetField("_workspace", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(editor)!;
        using var second = new DocumentEditorViewModel(context);
        await second.OpenPathAsync(editor.OpenedDocument!.RelativePath);

        second.Text = "Changed in the window";
        Assert.True(await second.TrySaveAsync());

        await Eventually(() => editor.Text == "Changed in the window");
        Assert.False(editor.IsDirty);
    }

    [Fact]
    public async Task A_save_in_another_editor_does_not_replace_unsaved_text()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        var context = (WorkspaceContext)typeof(DocumentEditorViewModel)
            .GetField("_workspace", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(editor)!;
        using var second = new DocumentEditorViewModel(context);
        await second.OpenPathAsync(editor.OpenedDocument!.RelativePath);

        editor.Text = "Mine, unsaved";
        second.Text = "Changed in the window";
        Assert.True(await second.TrySaveAsync());
        await Task.Delay(200);

        Assert.Equal("Mine, unsaved", editor.Text);
    }

    [Fact]
    public async Task Changed_text_is_saved_by_itself_after_the_delay()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        editor.AutoSaveDelay = TimeSpan.FromMilliseconds(30);

        editor.Text = "Typed";
        Assert.True(editor.IsDirty);
        await Eventually(() => !editor.IsDirty);

        Assert.Contains("Typed", File.ReadAllText(FileOf("one")));
    }

    [Fact]
    public async Task The_unsaved_banner_is_not_shown_while_the_text_is_saved_by_itself()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        editor.IsPreviewMode = false;

        editor.Text = "Typing";

        Assert.True(editor.IsDirty);
        Assert.False(editor.ShowUnsavedBanner);
    }

    [Fact]
    public async Task Reading_the_list_again_after_a_save_keeps_the_rows_that_did_not_change()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        var two = Item(list, "Two");
        var oldOne = Item(list, "One");
        var rows = list.Rows.ToList();

        editor.Text = "Changed first text";
        Assert.True(await editor.TrySaveAsync());
        var changes = new List<System.Collections.Specialized.NotifyCollectionChangedAction>();
        list.Rows.CollectionChanged += (_, e) => changes.Add(e.Action);
        await list.RefreshAsync();

        Assert.Same(two, Item(list, "Two")); // the same row, not a new one
        Assert.NotSame(oldOne, Item(list, "One")); // the saved one shows its new first line
        Assert.Equal(rows.Count, list.Rows.Count);
        Assert.DoesNotContain(System.Collections.Specialized.NotifyCollectionChangedAction.Reset, changes); // the list was not cleared
        Assert.Contains(list.Items, item => item.Preview == "Changed first text");
    }

    [Fact]
    public async Task Further_typing_postpones_the_save_by_itself()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        editor.AutoSaveDelay = TimeSpan.FromMilliseconds(400);

        editor.Text = "a";
        await Task.Delay(250);
        editor.Text = "ab";
        await Task.Delay(250);

        Assert.True(editor.IsDirty); // 500 ms since the first change, only 250 since the last
        await Eventually(() => !editor.IsDirty);
        Assert.Contains("ab", File.ReadAllText(FileOf("one")));
    }

    [Fact]
    public async Task AutoSaveNow_saves_without_waiting()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));

        editor.Text = "Left the editor";
        await editor.AutoSaveNowAsync();

        Assert.False(editor.IsDirty);
        Assert.Contains("Left the editor", File.ReadAllText(FileOf("one")));
    }

    [Fact]
    public async Task Nothing_is_saved_by_itself_when_the_setting_is_off()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        var context = (WorkspaceContext)typeof(DocumentEditorViewModel)
            .GetField("_workspace", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(editor)!;
        context.Current!.Settings.AutoSave = false;
        editor.AutoSaveDelay = TimeSpan.FromMilliseconds(30);

        editor.Text = "Stays unsaved";
        await editor.AutoSaveNowAsync();
        await Task.Delay(200);

        Assert.True(editor.IsDirty);
        Assert.DoesNotContain("Stays unsaved", File.ReadAllText(FileOf("one")));
    }

    [Fact]
    public async Task A_failed_save_by_itself_is_not_repeated_until_the_text_is_saved_by_hand()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        editor.AutoSaveDelay = TimeSpan.FromMilliseconds(30);
        File.WriteAllText(FileOf("one"), "---\n_title: One\n---\nChanged elsewhere"); // the file moved on: a save is a conflict
        File.SetLastWriteTimeUtc(FileOf("one"), DateTime.UtcNow.AddMinutes(5));

        editor.Text = "Mine";
        await Eventually(() => editor.Message.Length > 0);
        Assert.NotEmpty(editor.Message);

        Assert.True(editor.ShowUnsavedBanner); // the save by itself failed: now the text is shown as unsaved
        editor.Message = string.Empty;
        editor.Text = "Mine, more";
        await Task.Delay(300);

        Assert.Empty(editor.Message); // no second attempt
        Assert.True(editor.IsDirty);
    }

    private static async Task Eventually(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task Full_preview_takes_the_place_of_the_editor_and_hides_the_block_preview()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));

        Assert.True(editor.ShowEditor);
        Assert.False(editor.ShowPreview);

        editor.TogglePeekCommand.Execute(null);
        Assert.True(editor.ShowPeek);

        editor.TogglePreviewCommand.Execute(null);
        Assert.False(editor.ShowEditor);
        Assert.True(editor.ShowPreview);
        Assert.False(editor.ShowPeek);

        editor.TogglePreviewCommand.Execute(null); // back in edit mode the block preview returns
        Assert.True(editor.ShowEditor);
        Assert.True(editor.ShowPeek);
    }

    [Fact]
    public async Task Block_preview_follows_the_block_at_the_caret_or_the_selection_and_closes_with_another_document()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        editor.Text = "# Title\n\nFirst paragraph\n\nSecond paragraph";

        editor.UpdatePeek(0, 0);
        Assert.Equal(string.Empty, editor.PeekMarkdown); // closed: nothing is worked out

        editor.TogglePeekCommand.Execute(null);
        editor.UpdatePeek(editor.Text.IndexOf("First", StringComparison.Ordinal), 0);
        Assert.Equal("First paragraph", editor.PeekMarkdown);

        editor.UpdatePeek(editor.Text.IndexOf("Second", StringComparison.Ordinal), 6);
        Assert.Equal("Second", editor.PeekMarkdown);

        await editor.OpenAsync(Item(list, "Two"));
        Assert.False(editor.IsPeekOpen);
        Assert.Equal(string.Empty, editor.PeekMarkdown);
    }

    [Fact]
    public async Task Editing_marks_it_unsaved_and_saving_writes_the_file()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));

        editor.Text = "Changed text";
        Assert.True(editor.IsDirty);
        Assert.True(editor.SaveCommand.CanExecute(null));
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.False(editor.IsDirty);
        Assert.Contains("Changed text", File.ReadAllText(FileOf("one")));
        Assert.Contains("_title: One", File.ReadAllText(FileOf("one")));
    }

    [Fact]
    public async Task Opening_another_document_saves_unsaved_changes_first()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        editor.Text = "Changed text";

        await editor.OpenAsync(Item(list, "Two"));

        Assert.Equal("Two", editor.DocumentTitle);
        Assert.Contains("Changed text", File.ReadAllText(FileOf("one")));
    }

    [Fact]
    public async Task A_file_changed_outside_is_not_overwritten_and_the_text_stays()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        editor.Text = "My change";
        await Task.Delay(50);
        File.WriteAllText(FileOf("one"), "---\n_title: One\n---\nChanged elsewhere");
        File.SetLastWriteTimeUtc(FileOf("one"), DateTime.UtcNow.AddMinutes(5));

        var saved = await editor.TrySaveAsync();
        await editor.OpenAsync(Item(list, "Two"));

        Assert.False(saved);
        Assert.True(editor.ShowsProblem);
        Assert.True(editor.IsDirty);
        Assert.Equal("My change", editor.Text);
        Assert.Equal("One", editor.DocumentTitle); // did not move on, so the text is not lost
        Assert.Contains("Changed elsewhere", File.ReadAllText(FileOf("one")));
    }

    [Fact]
    public async Task Showing_the_same_document_again_does_not_reload_it()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        editor.Text = "Typing";

        await editor.OpenAsync(Item(list, "One"));

        Assert.Equal("Typing", editor.Text);
        Assert.True(editor.IsDirty);
    }

    [Fact]
    public async Task Choosing_nothing_closes_the_document()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));

        await editor.OpenAsync(null);

        Assert.False(editor.HasDocument);
        Assert.Equal(string.Empty, editor.Text);
        Assert.False(string.IsNullOrEmpty(editor.Message));
    }

    [Fact]
    public async Task The_boxes_show_the_status_and_type_and_a_change_is_saved_at_once_without_the_unsaved_text()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        Assert.Equal(DocumentStatus.Draft, editor.SelectedStatus?.Status);
        Assert.NotEmpty(editor.KindOptions);

        var changed = 0;
        editor.HeaderChanged += (_, _) => changed++;
        editor.Text = "First text, edited";
        editor.SelectedStatus = editor.StatusOptions.Single(option => option.Status == DocumentStatus.Editing);
        await Task.Delay(300);

        var file = File.ReadAllText(FileOf("one"));
        Assert.Contains("_status: editing", file);
        Assert.Contains("First text", file);
        Assert.DoesNotContain("edited", file);
        Assert.Equal("First text, edited", editor.Text); // the unsaved text stays in the editor
        Assert.Equal(1, changed);
    }

    [Fact]
    public async Task The_flag_and_the_AI_tag_are_toggled_and_saved_without_the_unsaved_text()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        Assert.False(editor.IsFlagged);
        Assert.False(editor.HasAiTag);
        Assert.True(editor.ToggleAiTagCommand.CanExecute(null));

        editor.Text = "First text, edited";
        editor.ToggleFlagCommand.Execute(null);
        editor.ToggleAiTagCommand.Execute(null);
        await Task.Delay(1200);

        var file = File.ReadAllText(FileOf("one"));
        Assert.Contains("_flagged: true", file);
        Assert.Contains("AI", file);
        Assert.DoesNotContain("edited", file);
        Assert.True(editor.IsFlagged);
        Assert.True(editor.HasAiTag);
        Assert.Equal("First text, edited", editor.Text);

        editor.ToggleFlagCommand.Execute(null);
        editor.ToggleAiTagCommand.Execute(null);
        await Task.Delay(1200);
        file = File.ReadAllText(FileOf("one"));
        Assert.DoesNotContain("_flagged", file);
        Assert.False(editor.HasAiTag);
    }

    private sealed class FakeLauncher : IFileLauncher
    {
        public List<string> Calls { get; } = [];

        public bool Open(string path) { Calls.Add("open " + path); return true; }

        public bool Reveal(string path) { Calls.Add("reveal " + path); return true; }

        public bool OpenUri(string uri) { Calls.Add("uri " + uri); return true; }
    }

    [Fact]
    public async Task An_out_document_shows_what_it_went_for_and_where_and_the_place_opens_when_it_can()
    {
        var (editor, list) = await CreateAsync();
        var launcher = new FakeLauncher();
        editor.Launcher = launcher;
        File.WriteAllText(FileOf("three"), "---\n_title: Three\n_status: out\n_outFor: Review\n_outTo: https://example.com/doc\n_outReturn: true\n---\nText");
        File.WriteAllText(FileOf("four"), "---\n_title: Four\n_status: out\n_outTo: Ana Horvat\n---\nText");
        list.SetStatusFilterCommand.Execute(string.Empty); // an out document that is not expected back is closed: the default filter hides it
        await list.RefreshAsync();

        Assert.False(editor.ShowOutRow); // nothing open
        await editor.OpenAsync(Item(list, "Three"));

        Assert.True(editor.ShowOutRow);
        Assert.Contains("Review", editor.OutLead);
        Assert.Equal("https://example.com/doc", editor.OutTo);
        Assert.True(editor.OutReturn);
        Assert.True(editor.OpenOutToCommand.CanExecute(null));
        editor.OpenOutToCommand.Execute(null);
        Assert.Equal(["uri https://example.com/doc"], launcher.Calls);

        await editor.OpenAsync(Item(list, "Four")); // a person: shown, but not a link
        Assert.True(editor.ShowOutRow);
        Assert.Equal("Ana Horvat", editor.OutTo);
        Assert.False(editor.OpenOutToCommand.CanExecute(null));

        await editor.OpenAsync(Item(list, "One")); // not out: no line
        Assert.False(editor.ShowOutRow);
        Assert.Equal(string.Empty, editor.OutTo);
    }

    [Fact]
    public async Task Block_edits_find_their_block_after_an_external_change()
    {
        var (editor, list) = await CreateAsync();
        File.WriteAllText(FileOf("one"), "---\n_title: One\n---\nAAA\n\nBBB\n\nCCC\n");
        await editor.OpenAsync(Item(list, "One"));
        await Eventually(() => editor.Text.Contains("BBB"));
        var seen = editor.Text; // the dialog of block BBB opens now

        File.WriteAllText(FileOf("one"), "---\n_title: One\n---\nAAA\n\nAGENT\n\nBBB\n\nCCC\n");
        await Eventually(() => editor.Text.Contains("AGENT"));

        Assert.True(editor.EditBlock(seen, 1, "BBB mine"));
        Assert.Equal("AAA\n\nAGENT\n\nBBB mine\n\nCCC", editor.Text.TrimEnd());
        Assert.True(editor.InsertBlock(seen, 0, "Added"));
        Assert.True(editor.DeleteBlock(seen, 2));
        Assert.Equal("AAA\n\nAdded\n\nAGENT\n\nBBB mine", editor.Text.TrimEnd());
        Assert.True(await editor.TrySaveAsync());
    }

    [Fact]
    public async Task Block_edits_of_a_block_that_is_gone_change_nothing()
    {
        var (editor, list) = await CreateAsync();
        await editor.OpenAsync(Item(list, "One"));
        editor.Text = "AAA\n\nBBB changed\n\nCCC\n";
        var text = editor.Text;
        const string seen = "AAA\n\nBBB\n\nCCC\n";

        Assert.False(editor.EditBlock(seen, 1, "mine"));
        Assert.False(editor.DeleteBlock(seen, 1));
        Assert.False(editor.InsertBlock(seen, 1, "mine"));
        Assert.Equal(text, editor.Text);
    }
}
