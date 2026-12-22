using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Navigation;
using Sniplake.ViewModels.Projects;

namespace Sniplake.ViewModels.Tests;

public sealed class HandOffTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-vm-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TempFolder.Delete(_temp);

    private sealed class ScriptedDialogs : IDialogService
    {
        public HandOffAnswer? Answer { get; set; }

        public HandOffViewModel? Asked { get; private set; }

        public string? Folder { get; set; }

        public Task<HandOffAnswer?> AskHandOffAsync(HandOffViewModel handOff)
        {
            Asked = handOff;
            return Task.FromResult(Answer);
        }

        public Task<string?> PickFolderAsync(string title) => Task.FromResult(Folder);

        public Task<string?> PromptAsync(string title, string prompt, string initialText = "") => Task.FromResult<string?>(null);

        public Task<bool> ConfirmAsync(string title, string message) => Task.FromResult(true);

        public Task<FolderDestination?> ChooseDestinationAsync(DestinationPickerViewModel picker) => Task.FromResult<FolderDestination?>(null);

        public Task ShowInfoAsync(string title, string message) => Task.CompletedTask;

        public Task<NewItemAnswer?> AskNewItemAsync(NewItemViewModel item) => Task.FromResult<NewItemAnswer?>(null);

        public Task<bool?> ConfirmOrCancelAsync(string title, string message) => Task.FromResult<bool?>(null);

        public Task<ProjectInfo?> EditProjectAsync(ProjectInfo initial, bool isNew) => Task.FromResult<ProjectInfo?>(null);

        public Task<KindAppearanceEdit?> EditKindAsync(DocumentKind kind, ProjectInfo info, string kindName) => Task.FromResult<KindAppearanceEdit?>(null);

        public Task<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?> ChooseStatusMovesAsync(IReadOnlyList<StatusInUse> affected, IReadOnlyList<DocumentStatus> targets) =>
            Task.FromResult<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?>(null);

        public Task<bool> EditSettingsAsync(Settings.SettingsViewModel settings) => Task.FromResult(false);

        public Task ShowErrorAsync(string message) => Task.CompletedTask;
    }

    private async Task<(DocumentEditorViewModel Editor, string File, ScriptedDialogs Dialogs)> CreateAsync()
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);
        var project = Path.Combine(root, "projects", "Alpha");
        Directory.CreateDirectory(Path.Combine(project, "notes"));
        await ProjectInfoFile.WriteAsync(project, new ProjectInfo("Alpha", Kinds: new() { ["note"] = new() }));
        var file = Path.Combine(project, "notes", "one.md");
        File.WriteAllText(file, "---\n_title: One\n---\nFirst text");

        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        var context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), root));
        var dialogs = new ScriptedDialogs();
        var editor = new DocumentEditorViewModel(context, dialogs);
        await context.LoadAsync();
        await editor.OpenPathAsync("Alpha/notes/one.md");
        return (editor, file, dialogs);
    }

    private static Task Settle() => Task.Delay(1200);

    [Fact]
    public async Task Choosing_out_asks_for_the_hand_off_and_saves_it_and_remembers_the_purpose()
    {
        var (editor, file, dialogs) = await CreateAsync();
        dialogs.Answer = new HandOffAnswer(new HandOff("Review", "Ana", true), null);

        editor.SelectedStatus = editor.StatusOptions.Single(o => o.Status == DocumentStatus.Out);
        await Settle();

        var text = File.ReadAllText(file);
        Assert.Contains("_status: out", text);
        Assert.Contains("Review", text);
        Assert.Contains("Ana", text);
        Assert.True(editor.IsOut);
        Assert.Contains("Review", dialogs.Asked!.Purposes);
    }

    [Fact]
    public async Task Cancelling_the_hand_off_leaves_the_status_as_it_was()
    {
        var (editor, file, dialogs) = await CreateAsync();
        dialogs.Answer = null;

        editor.SelectedStatus = editor.StatusOptions.Single(o => o.Status == DocumentStatus.Out);
        await Settle();

        Assert.DoesNotContain("_status", File.ReadAllText(file));
        Assert.Equal(DocumentStatus.Draft, editor.SelectedStatus?.Status);
    }

    [Fact]
    public async Task The_export_chosen_in_the_dialog_writes_the_saved_text_to_the_folder()
    {
        var (editor, _, dialogs) = await CreateAsync();
        var folder = Path.Combine(_temp, "export");
        Directory.CreateDirectory(folder);
        dialogs.Answer = new HandOffAnswer(new HandOff("Review", "", false), new ExportTarget(ExportFormat.Html, folder));

        editor.SelectedStatus = editor.StatusOptions.Single(o => o.Status == DocumentStatus.Out);
        await Settle();

        var exported = Assert.Single(Directory.GetFiles(folder));
        Assert.EndsWith(".html", exported);
        Assert.Contains("First text", File.ReadAllText(exported));
        Assert.Contains(Path.GetFileName(exported), editor.StatusText);
    }

    [Fact]
    public async Task The_dialog_asks_for_a_folder_when_export_is_chosen_without_one_and_gives_up_when_none_is_picked()
    {
        var dialogs = new ScriptedDialogs();
        var folder = Path.Combine(_temp, "target");
        Directory.CreateDirectory(folder);
        var viewModel = new HandOffViewModel(null, [], [], dialogs) { ExportAlso = true, Folder = string.Empty };

        Assert.Null(await viewModel.BuildAsync()); // no folder picked

        dialogs.Folder = folder;
        var answer = await viewModel.BuildAsync();
        Assert.NotNull(answer?.Export);
        Assert.Equal(folder, answer!.Export!.Folder);

        viewModel.ExportAlso = false;
        Assert.Null((await viewModel.BuildAsync())!.Export);
    }
}
