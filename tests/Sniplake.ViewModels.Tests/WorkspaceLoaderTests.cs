using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Tests;

public sealed class WorkspaceLoaderTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-vm-" + Guid.NewGuid().ToString("N"));

    public WorkspaceLoaderTests() => Directory.CreateDirectory(_temp);

    public void Dispose() => TempFolder.Delete(_temp);

    private SettingsService Settings() => new(Path.Combine(_temp, "config", "settings.json"));

    private static WorkspaceLoader Loader(ISettingsService settings, string defaultFolder) =>
        new(settings, new RootFolderService(), defaultFolder);

    [Fact]
    public async Task First_run_creates_default_workspace_and_structure()
    {
        var folder = Path.Combine(_temp, "Documents", "Sniplake");
        var settings = Settings();

        var result = await Loader(settings, folder).LoadAsync();

        Assert.True(result.Succeeded);
        Assert.Equal(WorkspaceCatalog.DefaultName, result.Session!.Workspace.Name);
        Assert.Equal(folder, result.Session.Paths.Root);
        Assert.True(Directory.Exists(result.Session.Paths.Projects));
        var saved = await settings.LoadAsync();
        Assert.Equal(folder, saved.RootFolder);
    }

    [Fact]
    public async Task Existing_workspace_is_loaded_and_default_folder_is_not_created()
    {
        var root = Path.Combine(_temp, "mine");
        Directory.CreateDirectory(root);
        var settings = Settings();
        var stored = new AppSettings();
        stored.Workspaces.Add(new Workspace("Work", root));
        stored.ActiveWorkspace = "Work";
        await settings.SaveAsync(stored);
        var defaultFolder = Path.Combine(_temp, "unused");

        var result = await Loader(settings, defaultFolder).LoadAsync();

        Assert.True(result.Succeeded);
        Assert.Equal("Work", result.Session!.Workspace.Name);
        Assert.False(Directory.Exists(defaultFolder));
    }

    [Fact]
    public async Task Missing_root_folder_is_reported_not_created()
    {
        var root = Path.Combine(_temp, "gone");
        var settings = Settings();
        var stored = new AppSettings();
        stored.Workspaces.Add(new Workspace("Work", root));
        stored.ActiveWorkspace = "Work";
        await settings.SaveAsync(stored);

        var result = await Loader(settings, Path.Combine(_temp, "unused")).LoadAsync();

        Assert.False(result.Succeeded);
        Assert.Equal(WorkspaceLoadError.RootMissing, result.Error);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task Context_raises_changed_and_keeps_session_when_reload_fails()
    {
        var root = Path.Combine(_temp, "mine");
        Directory.CreateDirectory(root);
        var settings = Settings();
        var stored = new AppSettings();
        stored.Workspaces.Add(new Workspace("Work", root));
        stored.ActiveWorkspace = "Work";
        await settings.SaveAsync(stored);
        var context = new WorkspaceContext(Loader(settings, Path.Combine(_temp, "unused")));
        var changes = 0;
        context.Changed += (_, _) => changes++;

        await context.LoadAsync();
        var first = context.Current;
        Directory.Delete(root, recursive: true);
        var second = await context.LoadAsync();

        Assert.NotNull(first);
        Assert.False(second.Succeeded);
        Assert.Same(first, context.Current);
        Assert.Equal(2, changes);
    }
}
