using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Tests;

public sealed class FolderTreePaneViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-vm-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TempFolder.Delete(_temp);

    private async Task<(FolderTreePaneViewModel Pane, NavigationPaneViewModel Navigation, WorkspaceContext Context)> CreateAsync()
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);
        var project = Path.Combine(root, "projects", "Alpha");
        Directory.CreateDirectory(Path.Combine(project, "notes"));
        await ProjectInfoFile.WriteAsync(project, new ProjectInfo("Alpha", Kinds: new() { ["note"] = new() }));
        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        var context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), root));
        var navigation = new NavigationPaneViewModel();
        var pane = new FolderTreePaneViewModel(context, navigation);
        await context.LoadAsync();
        await pane.RefreshAsync();
        return (pane, navigation, context);
    }

    [Fact]
    public async Task Workbench_shows_the_projects()
    {
        var (pane, _, _) = await CreateAsync();

        var root = Assert.Single(pane.Roots);
        Assert.True(root.IsProjectsRoot);
        Assert.Equal(string.Empty, root.Path);
        Assert.True(root.IsExpanded);
        Assert.False(root.CanRename || root.CanDelete || root.CanMove || root.CanCreateFolderIn);
        var project = Assert.Single(root.Children);
        Assert.Equal("Alpha", project.Title);
        Assert.Single(project.Children);
    }

    [Fact]
    public async Task A_section_without_folders_shows_an_empty_tree()
    {
        var (pane, navigation, _) = await CreateAsync();

        navigation.Select(MainSection.Search);
        await pane.RefreshAsync();

        Assert.Empty(pane.Roots);
    }

    [Fact]
    public async Task Refresh_keeps_the_selected_folder()
    {
        var (pane, _, _) = await CreateAsync();
        pane.SelectedNode = pane.Roots[0].Children[0];

        await pane.RefreshAsync();

        Assert.Equal("Alpha", pane.SelectedNode?.Path);
    }
}
