using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Layout;

namespace Sniplake.ViewModels.Tests;

public sealed class StatusBarViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-statusbar-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_temp))
        {
            Directory.Delete(_temp, recursive: true);
        }
    }

    private async Task<(WorkspaceContext Context, StatusBarViewModel Bar)> SetUpAsync()
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);
        Directory.CreateDirectory(Path.Combine(root, "projects", "Alpha"));
        Directory.CreateDirectory(Path.Combine(root, "projects", "Beta"));
        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        var context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), root));
        var bar = new StatusBarViewModel(context);
        await context.LoadAsync();
        return (context, bar);
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20);
        }

        Assert.True(condition());
    }

    [Fact]
    public async Task Lists_the_projects_and_shows_no_focus_at_first()
    {
        var (_, bar) = await SetUpAsync();
        await WaitAsync(() => bar.FocusMenu.Count == 2);

        Assert.False(bar.HasFocus);
        Assert.Equal(["Alpha", "Beta"], bar.FocusMenu.Select(entry => entry.Title.Trim(' ', '✓')));
    }

    [Fact]
    public async Task Choosing_a_project_in_the_menu_locks_the_focus_and_the_bar_shows_it()
    {
        var (context, bar) = await SetUpAsync();
        await WaitAsync(() => bar.FocusMenu.Count == 2);

        bar.FocusMenu.First(entry => entry.Title.Contains("Beta")).Command.Execute(null);

        await WaitAsync(() => bar.HasFocus);
        Assert.Equal("Beta", bar.FocusText);
        Assert.Equal("Beta", context.Current!.Focus!.Current);
        Assert.Contains(bar.FocusMenu, entry => entry.IsCommand); // "Remove focus" is offered now
    }

    [Fact]
    public async Task Shows_a_focus_that_is_already_in_the_settings_and_follows_a_change_made_elsewhere()
    {
        var (context, bar) = await SetUpAsync();
        await context.Current!.Focus!.SetAsync("Alpha"); // like the tree's menu

        await WaitAsync(() => bar.FocusText == "Alpha");

        await context.Current.Focus.SetScopeAsync("Alpha/notes", FocusKind.Folder);
        await WaitAsync(() => bar.HasScope);
        Assert.Equal("notes", bar.ScopeText);

        await context.Current.Focus.SetAsync(null);
        await WaitAsync(() => !bar.HasFocus);
    }
}
