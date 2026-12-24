using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.McpCleanup;
using Sniplake.ViewModels.Projects;
using Sniplake.ViewModels.Templates;

namespace Sniplake.ViewModels.Tests;

public sealed class McpCleanupViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-cleanup-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TempFolder.Delete(_temp);

    private sealed class Confirming(bool answer) : IDialogService
    {
        public Task<string?> PromptAsync(string title, string prompt, string initialText = "") => Task.FromResult<string?>(null);
        public Task<bool> ConfirmAsync(string title, string message) => Task.FromResult(answer);
        public Task<FolderDestination?> ChooseDestinationAsync(DestinationPickerViewModel picker) => Task.FromResult<FolderDestination?>(null);
        public Task<NewItemAnswer?> AskNewItemAsync(NewItemViewModel item) => Task.FromResult<NewItemAnswer?>(null);
        public Task ShowInfoAsync(string title, string message) => Task.CompletedTask;
        public Task<bool?> ConfirmOrCancelAsync(string title, string message) => Task.FromResult<bool?>(null);
        public Task<ProjectInfo?> EditProjectAsync(ProjectInfo initial, bool isNew) =>
            Task.FromResult<ProjectInfo?>(null);
        public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);
        public Task<KindAppearanceEdit?> EditKindAsync(DocumentKind kind, ProjectInfo info, string kindName) =>
            Task.FromResult<KindAppearanceEdit?>(null);
        public Task<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?> ChooseStatusMovesAsync(
            IReadOnlyList<StatusInUse> affected, IReadOnlyList<DocumentStatus> targets) =>
            Task.FromResult<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?>(null);
        public Task<bool> EditSettingsAsync(Sniplake.ViewModels.Settings.SettingsViewModel settings) => Task.FromResult(false);
        public Task ShowErrorAsync(string message) => Task.CompletedTask;
    }

    private async Task<(McpCleanupViewModel Model, string Backups)> CreateAsync(bool confirm)
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);
        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        var context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), root));
        await context.LoadAsync();
        var backups = Path.Combine(_temp, "config", "mcp-backups");
        Directory.CreateDirectory(backups);
        var model = new McpCleanupViewModel(context, new Confirming(confirm));
        return (model, backups);
    }

    private static string WriteBackup(string folder, string name, int ageDays)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "old text");
        File.SetLastWriteTime(path, DateTime.Now.AddDays(-ageDays));
        return path;
    }

    [Fact]
    public async Task Only_copies_older_than_the_chosen_days_are_found_and_deleted_after_confirming()
    {
        var (model, backups) = await CreateAsync(confirm: true);
        var old = WriteBackup(backups, "old.md", 60);
        var recent = WriteBackup(backups, "recent.md", 2);

        await model.RefreshAsync();
        Assert.True(model.HasBackups);
        model.DeleteBackupsCommand.Execute(null);
        await WaitAsync(() => !File.Exists(old));

        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
    }

    [Fact]
    public async Task Declining_the_confirmation_keeps_the_copies()
    {
        var (model, backups) = await CreateAsync(confirm: false);
        var old = WriteBackup(backups, "old.md", 60);

        await model.RefreshAsync();
        await model.DeleteBackupsCommand.ExecuteAsync(null);

        Assert.True(File.Exists(old));
    }

    [Fact]
    public async Task Lowering_the_days_finds_more_copies()
    {
        var (model, backups) = await CreateAsync(confirm: true);
        WriteBackup(backups, "recent.md", 2);
        await model.RefreshAsync();
        Assert.False(model.HasBackups);

        model.Days = 1;
        await WaitAsync(() => model.HasBackups);

        Assert.True(model.HasBackups);
    }

    [Fact]
    public async Task Clearing_the_log_empties_it()
    {
        var (model, _) = await CreateAsync(confirm: true);
        var log = McpRequestLog.PathFor(Path.Combine(_temp, "config", "settings.json"));
        File.WriteAllText(log, "{}\n");
        await model.RefreshAsync();
        Assert.True(model.HasLog);

        await model.ClearLogCommand.ExecuteAsync(null);

        Assert.False(model.HasLog);
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(50);
        }
    }
}
