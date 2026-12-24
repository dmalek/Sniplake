using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;
using Sniplake.ViewModels.Search;

namespace Sniplake.ViewModels.Tests;

public sealed class SearchPaneViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-search-" + Guid.NewGuid().ToString("N"));
    private WorkspaceContext _context = null!;
    private NavigationPaneViewModel _navigation = null!;
    private FolderTreePaneViewModel _folders = null!;
    private DocumentListPaneViewModel _documents = null!;
    private SearchPaneViewModel _search = null!;
    private PlaceholderPaneViewModel _other = null!;

    public void Dispose() => TempFolder.Delete(_temp);

    private async Task SetUpAsync()
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);
        var alpha = Path.Combine(root, "projects", "Alpha");
        Directory.CreateDirectory(Path.Combine(alpha, "notes", "Rules"));
        await ProjectInfoFile.WriteAsync(alpha, new ProjectInfo("Alpha", Kinds: new() { ["note"] = new() }));
        File.WriteAllText(Path.Combine(alpha, "notes", "Rules", "open.md"), "---\n_id: d1\n_title: Open rules\n_status: editing\n_tags: [law]\n---\nthe quick fox");
        File.WriteAllText(Path.Combine(alpha, "notes", "Rules", "closed.md"), "---\n_id: d2\n_title: Closed rules\n_status: obsolete\n---\nthe quick dog");

        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        _context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), root));
        _navigation = new NavigationPaneViewModel();
        _folders = new FolderTreePaneViewModel(_context, _navigation);
        _documents = new DocumentListPaneViewModel(_context, _navigation, _folders);
        _other = new PlaceholderPaneViewModel("other", "Other", 3);
        _search = new SearchPaneViewModel(_context, _navigation, [_other]);
        await _context.LoadAsync();
    }

    private async Task ShowAsync()
    {
        _navigation.Select(MainSection.Search);
        await _search.LoadAsync();
    }

    [Fact]
    public async Task The_page_takes_the_place_of_the_other_panes_and_gives_it_back()
    {
        await SetUpAsync();
        Assert.False(_search.IsVisible);

        _navigation.Select(MainSection.Search);
        Assert.True(_search.IsVisible);
        Assert.False(_other.IsVisible);

        _navigation.Select(MainSection.Projects);
        Assert.False(_search.IsVisible);
        Assert.True(_other.IsVisible);
    }

    [Fact]
    public async Task A_pane_that_was_hidden_before_stays_hidden_afterwards()
    {
        await SetUpAsync();
        _other.IsVisible = false;

        _navigation.Select(MainSection.Search);
        _navigation.Select(MainSection.Projects);

        Assert.False(_other.IsVisible);
    }

    [Fact]
    public async Task It_lists_the_documents_of_the_projects_without_the_closed_ones_at_first()
    {
        await SetUpAsync();
        await ShowAsync();

        Assert.Equal(["Open rules"], _search.Results.Select(row => row.Title));
        Assert.Equal("editing", _search.Results[0].StatusKey);
        Assert.Contains("Rules", _search.Results[0].Location);
    }

    [Fact]
    public async Task The_status_choice_can_show_every_status()
    {
        await SetUpAsync();
        await ShowAsync();

        _search.StatusFilter = string.Empty;
        _search.Run();

        Assert.Equal(["Closed rules", "Open rules"], _search.Results.Select(row => row.Title).Order());
    }

    [Fact]
    public async Task The_text_limits_the_results()
    {
        await SetUpAsync();
        await ShowAsync();
        _search.StatusFilter = string.Empty;

        _search.QueryText = "quick";
        _search.Run();
        Assert.Equal(["Closed rules", "Open rules"], _search.Results.Select(row => row.Title).Order());
    }

    [Fact]
    public async Task Tags_are_offered_and_limit_the_results()
    {
        await SetUpAsync();
        await ShowAsync();
        Assert.Contains(_search.Tags, tag => tag.Name == "law");

        _search.StatusFilter = string.Empty;
        _search.Run();
        Assert.Equal(2, _search.Results.Count);

        _search.Tags.Single(tag => tag.Name == "law").IsSelected = true;
        _search.Run();
        Assert.Equal(["Open rules"], _search.Results.Select(row => row.Title));
        Assert.True(_search.HasSelectedTags);
    }

    [Fact]
    public async Task Picking_a_date_makes_the_quick_choice_a_custom_range_and_a_quick_choice_sets_the_dates()
    {
        await SetUpAsync();
        await ShowAsync();

        _search.SelectedPreset = DatePreset.Today;
        Assert.Equal(DateTime.Today, _search.From);
        Assert.Equal(DateTime.Today, _search.To);

        _search.From = DateTime.Today.AddDays(-3);
        Assert.Equal(DatePreset.Custom, _search.SelectedPreset);
    }

    [Fact]
    public async Task Reset_goes_back_to_the_starting_criteria()
    {
        await SetUpAsync();
        await ShowAsync();
        _search.QueryText = "nothing like this";
        _search.StatusFilter = "done";
        _search.Run();
        Assert.Empty(_search.Results);

        _search.ResetCommand.Execute(null);

        Assert.Equal(string.Empty, _search.QueryText);
        Assert.Equal(DocumentListPaneViewModel.NotObsoleteFilter, _search.StatusFilter);
        Assert.Equal(["Open rules"], _search.Results.Select(row => row.Title));
    }

    [Fact]
    public async Task Opening_a_result_asks_for_it_and_the_opener_shows_the_document()
    {
        await SetUpAsync();
        await ShowAsync();
        SearchResult? asked = null;
        _search.OpenRequested += (_, result) => asked = result;

        _search.SelectedResult = _search.Results.Single();
        _search.OpenSelected();

        Assert.Equal("Open rules", asked?.Document?.Title);

        await new SearchResultOpener(_navigation, _folders, _documents).OpenAsync(asked!);

        Assert.Equal(MainSection.Projects, _navigation.SelectedSection);
        Assert.Equal("Alpha/notes/Rules", _folders.SelectedNode?.Path);
        Assert.Equal("Open rules", _documents.SelectedItem?.Title);
    }

    [Fact]
    public async Task Opening_a_closed_document_clears_the_status_filter_of_the_list_that_would_hide_it()
    {
        await SetUpAsync();
        await ShowAsync();
        _search.StatusFilter = string.Empty;
        _search.Run();
        var closed = _search.Results.Single(row => row.Title == "Closed rules");

        await new SearchResultOpener(_navigation, _folders, _documents).OpenAsync(closed.Result);

        Assert.Equal("Closed rules", _documents.SelectedItem?.Title);
    }

}
