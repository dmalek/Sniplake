using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Tests;

public class NavigationPaneViewModelTests
{
    [Fact]
    public void Starts_on_the_workbench_with_only_it_selected()
    {
        var pane = new NavigationPaneViewModel();

        Assert.Equal(MainSection.Projects, pane.SelectedSection);
        var selected = pane.PrimaryItems.Concat(pane.ToolItems).Where(item => item.IsSelected).ToList();
        Assert.Equal([MainSection.Projects], selected.Select(item => item.Section));
    }

    [Fact]
    public void Activating_a_section_selects_it_and_deselects_the_previous()
    {
        var pane = new NavigationPaneViewModel();
        var search = pane.PrimaryItems.Single(item => item.Section == MainSection.Search);

        pane.ActivateCommand.Execute(search);

        Assert.Equal(MainSection.Search, pane.SelectedSection);
        Assert.True(search.IsSelected);
        Assert.False(pane.PrimaryItems.Single(item => item.Section == MainSection.Projects).IsSelected);
    }

    [Fact]
    public void Activating_an_action_raises_the_event_and_keeps_the_section()
    {
        var pane = new NavigationPaneViewModel();
        MainSection? requested = null;
        pane.ActionRequested += (_, section) => requested = section;
        var settings = pane.FooterItems.Single(item => item.Section == MainSection.Settings);

        pane.ActivateCommand.Execute(settings);

        Assert.Equal(MainSection.Settings, requested);
        Assert.Equal(MainSection.Projects, pane.SelectedSection);
        Assert.False(settings.IsSelected);
    }

    [Fact]
    public void Every_item_has_a_translated_title_and_an_icon()
    {
        var pane = new NavigationPaneViewModel();

        Assert.All(pane.PrimaryItems.Concat(pane.ToolItems).Concat(pane.FooterItems), item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.Title) || item.Title.Contains('.'));
            Assert.False(string.IsNullOrWhiteSpace(item.Icon));
        });
        Assert.All(pane.FooterItems, item => Assert.True(item.IsAction));
    }

    [Fact]
    public void Toggling_the_menu_switches_between_the_full_menu_and_a_narrow_rail()
    {
        var pane = new NavigationPaneViewModel();
        var full = pane.Width;

        pane.ToggleCompactCommand.Execute(null);

        Assert.True(pane.IsCompact);
        Assert.False(pane.IsFull);
        Assert.True(pane.Width < full);
        Assert.Equal(pane.Width, pane.MinWidth);
        Assert.False(pane.IsResizable);

        pane.ToggleCompactCommand.Execute(null);

        Assert.False(pane.IsCompact);
        Assert.Equal(full, pane.Width);
        Assert.True(pane.IsResizable);
    }
}
