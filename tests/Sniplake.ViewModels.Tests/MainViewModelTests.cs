using Sniplake.ViewModels.ImportLog;
using Sniplake.ViewModels.McpLog;
using Sniplake.ViewModels.ActionsPage;
using Sniplake.ViewModels.Search;
using Sniplake.ViewModels.Templates;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Layout;

namespace Sniplake.ViewModels.Tests;

public sealed class MainViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-vm-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TempFolder.Delete(_temp);

    [Fact]
    public void Panes_are_ordered_by_their_order_value()
    {
        var viewModel = Create(
            new PlaceholderPaneViewModel("b", "B", order: 2),
            new PlaceholderPaneViewModel("a", "A", order: 1),
            new PlaceholderPaneViewModel("c", "C", order: 3));

        Assert.Equal(["a", "b", "c"], viewModel.Panes.Select(pane => pane.Id));
    }

    [Fact]
    public void Default_layout_has_the_areas_in_order_and_only_the_editor_fills_the_rest()
    {
        var panes = MainLayout.CreateDefaultPanes(NewContext()).OrderBy(pane => pane.Order).ToList();

        Assert.Equal(
            [MainLayout.Navigation, MainLayout.Folders, MainLayout.Documents, MainLayout.Editor, SearchPaneViewModel.PaneId, TemplatesPaneViewModel.PaneId, ActionsPaneViewModel.PaneId, McpLogPaneViewModel.PaneId, ImportLogPaneViewModel.PaneId, MainLayout.SidePanel, MainLayout.SideRail, Projects.ProjectHomePaneViewModel.PaneId, Projects.WorkbenchHomePaneViewModel.PaneId],
            panes.Select(pane => pane.Id));
        Assert.Equal(panes.Count, panes.Select(pane => pane.Order).Distinct().Count());
        Assert.Equal([MainLayout.Editor, SearchPaneViewModel.PaneId, TemplatesPaneViewModel.PaneId, ActionsPaneViewModel.PaneId, McpLogPaneViewModel.PaneId, ImportLogPaneViewModel.PaneId, Projects.ProjectHomePaneViewModel.PaneId, Projects.WorkbenchHomePaneViewModel.PaneId], panes.Where(pane => pane.Width is null).Select(pane => pane.Id));
        Assert.All(
            panes.Where(pane => !string.IsNullOrEmpty(pane.Title)),
            pane => Assert.False(pane.Title.StartsWith("layout.", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_view_menu_starts_with_the_workbench_and_has_a_separator_between_the_pages_and_the_panels()
    {
        var main = new MainViewModel(NewContext(), MainLayout.CreateDefaultPanes(NewContext()));

        var titles = main.ViewMenu.Select(entry => entry.IsSeparator ? "-" : entry.Title).ToList();
        Assert.Equal(Sniplake.Core.Localization.Loc.T("common.workbench"), titles[0]);
        var separator = titles.IndexOf("-");
        Assert.Equal(Sniplake.Core.Localization.Loc.T("actions.menu"), titles[separator - 1]);
        Assert.Equal(4, separator); // workbench, search, templates, actions
        Assert.DoesNotContain("-", titles.Skip(separator + 1));
        Assert.True(titles.Count > separator + 1); // the panels follow
    }

    [Fact]
    public void Side_panel_starts_closed_and_the_rail_is_always_there()
    {
        var panes = MainLayout.CreateDefaultPanes(NewContext());

        Assert.False(panes.Single(pane => pane.Id == MainLayout.SidePanel).IsVisible);
        Assert.True(panes.Single(pane => pane.Id == MainLayout.SideRail).IsVisible);
    }

    [Fact]
    public async Task Initialize_loads_workspace_and_names_it_in_status()
    {
        var viewModel = Create(MainLayout.CreateDefaultPanes(NewContext()).ToArray());

        await viewModel.InitializeAsync();

        Assert.True(viewModel.IsLoaded);
        Assert.Contains(WorkspaceCatalog.DefaultName, viewModel.StatusText);
        Assert.Contains(Path.Combine(_temp, "Sniplake"), viewModel.StatusText);
    }

    private WorkspaceContext NewContext() => new(new WorkspaceLoader(
        new SettingsService(Path.Combine(_temp, "config", "settings.json")), new RootFolderService(), Path.Combine(_temp, "Sniplake")));

    private MainViewModel Create(params PaneViewModel[] panes)
    {
        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        var loader = new WorkspaceLoader(settings, new RootFolderService(), Path.Combine(_temp, "Sniplake"));
        return new MainViewModel(new WorkspaceContext(loader), panes);
    }
}
