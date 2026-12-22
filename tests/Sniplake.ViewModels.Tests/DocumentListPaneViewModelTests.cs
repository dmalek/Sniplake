using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Tests;

public sealed class DocumentListPaneViewModelTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "sniplake-vm-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TempFolder.Delete(_temp);

    private async Task<(DocumentListPaneViewModel List, FolderTreePaneViewModel Tree, NavigationPaneViewModel Navigation)> CreateAsync(string? defaultFilter = null)
    {
        var root = Path.Combine(_temp, "Sniplake");
        await new RootFolderService().EnsureStructureAsync(root);

        var project = Path.Combine(root, "projects", "Alpha");
        Directory.CreateDirectory(Path.Combine(project, "notes", "Topic"));
        Directory.CreateDirectory(Path.Combine(project, "analysis"));
        await ProjectInfoFile.WriteAsync(project, new ProjectInfo("Alpha", Kinds: new()
        {
            ["note"] = new(),
            ["analysis"] = new(),
        }));
        File.WriteAllText(Path.Combine(project, "notes", "old.md"), "---\n_title: Old note\n_updated: 2026-01-01T10:00:00\n---\nText");
        File.WriteAllText(Path.Combine(project, "notes", "new.md"), "---\n_title: New note\n_updated: 2026-03-01T10:00:00\n_status: done\n---\nText");
        File.WriteAllText(Path.Combine(project, "notes", "deep.md"), "---\n_title: Deep note\n_updated: 2026-02-01T10:00:00\n---\nText");
        File.WriteAllText(Path.Combine(project, "analysis", "a.md"), "---\n_title: An analysis\n---\nText");

        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        if (defaultFilter is not null)
        {
            var stored = await settings.LoadAsync();
            stored.DefaultStatusFilter = defaultFilter;
            await settings.SaveAsync(stored);
        }

        var context = new WorkspaceContext(new WorkspaceLoader(settings, new RootFolderService(), root));
        var navigation = new NavigationPaneViewModel();
        var tree = new FolderTreePaneViewModel(context, navigation);
        var list = new DocumentListPaneViewModel(context, navigation, tree);
        await context.LoadAsync();
        await tree.RefreshAsync();
        return (list, tree, navigation);
    }

    [Fact]
    public async Task The_list_starts_with_the_default_status_filter_of_the_settings()
    {
        var (list, tree, _) = await CreateAsync(StatusFilters.NotObsolete);
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");
        await list.RefreshAsync();

        Assert.Equal(StatusFilters.NotObsolete, list.StatusFilter);
        Assert.True(list.StatusFilterIsNotObsolete);
    }

    [Fact]
    public async Task The_default_status_filter_is_there_before_any_folder_is_chosen()
    {
        var (list, _, _) = await CreateAsync(StatusFilters.NotObsolete);
        await list.RefreshAsync();

        Assert.Equal(StatusFilters.NotObsolete, list.StatusFilter);
    }

    [Fact]
    public async Task The_toolbar_names_the_folder_and_the_kind_of_what_is_created()
    {
        var (list, tree, navigation) = await CreateAsync();
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");
        await list.RefreshAsync();

        Assert.Equal(tree.SelectedNode.Title, list.ListTitle);
        Assert.True(list.CanCreate);
        Assert.True(list.ShowStatusFilter);
    }

    [Fact]
    public async Task The_status_filter_lists_one_status_or_every_one_and_the_order_can_follow_the_status()
    {
        var (list, tree, _) = await CreateAsync();
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");

        list.SetStatusFilterCommand.Execute("done");
        await list.RefreshAsync();
        Assert.Equal(["New note"], list.Items.Select(item => item.Title));
        Assert.True(list.HasStatusFilter);

        list.SetStatusFilterCommand.Execute(string.Empty);
        list.SortByStatus = true;
        await list.RefreshAsync();
        Assert.Equal(3, list.Items.Count);
        Assert.Equal("New note", list.Items[^1].Title); // drafts first, then done
        Assert.False(list.HasStatusFilter);
    }

    [Fact]
    public async Task The_counts_in_the_tree_follow_the_status_filter_and_the_flag_filter_of_the_list()
    {
        var (list, tree, _) = await CreateAsync();
        string Count() => tree.AllNodes().Single(node => node.Path == "Alpha/notes").CountText;

        var node = tree.AllNodes().Single(n => n.Path == "Alpha/notes");

        list.SetStatusFilterCommand.Execute(string.Empty);
        Assert.Equal("3", Count()); // the three documents lying directly in the folder; recounted in place, the tree is not rebuilt
        Assert.Same(node, tree.AllNodes().Single(n => n.Path == "Alpha/notes"));

        list.SetStatusFilterCommand.Execute("done");
        Assert.Equal("1", Count());

        list.SetStatusFilterCommand.Execute("obsolete");
        Assert.Equal(string.Empty, Count());

        list.SetStatusFilterCommand.Execute(string.Empty);
        list.OnlyFlagged = true; // none of them is flagged
        Assert.Equal(string.Empty, Count());

        await tree.RefreshAsync(); // a rebuilt tree counts with the same filter
        Assert.Equal(string.Empty, Count());
    }

    [Fact]
    public async Task Grouping_by_status_starts_a_group_at_each_status_and_none_leaves_the_list_flat()
    {
        var (list, tree, _) = await CreateAsync();
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");
        list.SetStatusFilterCommand.Execute(string.Empty);

        list.SetGroupingCommand.Execute("2");
        await list.RefreshAsync();
        var headers = list.Rows.OfType<DocumentGroupHeader>().ToList();
        Assert.Equal(2, headers.Count);
        Assert.True(list.Rows[0] is DocumentGroupHeader); // a header comes before the documents of its group
        Assert.Contains(headers, header => header.IsStatus && header.StatusKey == "done" && header.Count == 1);
        Assert.Equal(3, headers.Sum(header => header.Count));
        Assert.Equal("New note", list.Items[^1].Title); // editing/draft first, done last
        Assert.Equal(3, list.Items.Count); // the headers are not documents

        list.SetGroupingCommand.Execute("0");
        await list.RefreshAsync();
        Assert.DoesNotContain(list.Rows, row => row is DocumentGroupHeader);
    }

    [Fact]
    public async Task Grouping_by_type_follows_the_order_of_the_project_and_puts_untyped_documents_last()
    {
        var (list, tree, _) = await CreateAsync();
        var project = Path.Combine(_temp, "Sniplake", "projects", "Alpha");
        File.WriteAllText(Path.Combine(project, "notes", "old.md"), "---\n_title: Old note\n_kind: analysis\n---\nText");
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");

        list.SetGroupingCommand.Execute("1");
        await list.RefreshAsync();

        Assert.Equal(5, list.Rows.Count); // two headers and three documents
        var first = Assert.IsType<DocumentGroupHeader>(list.Rows[0]);
        Assert.True(first.IsKind);
        Assert.Equal("Old note", Assert.IsType<DocumentItem>(list.Rows[1]).Title);
        Assert.Equal("#8A8A8A", Assert.IsType<DocumentGroupHeader>(list.Rows[2]).Color); // the documents without a type
    }

    [Fact]
    public async Task The_open_and_finished_filter_hides_only_the_obsolete_documents()
    {
        var (list, tree, _) = await CreateAsync();
        var notes = Path.Combine(_temp, "Sniplake", "projects", "Alpha", "notes");
        File.WriteAllText(Path.Combine(notes, "old.md"), "---\n_title: Old note\n_status: obsolete\n---\nText");
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");

        list.SetStatusFilterCommand.Execute(DocumentListPaneViewModel.NotObsoleteFilter);
        await list.RefreshAsync();

        Assert.DoesNotContain(list.Items, item => item.Title == "Old note");
        Assert.Equal(2, list.Items.Count); // the done one stays, unlike with the "Open" filter's closed ones
        Assert.True(list.StatusFilterIsNotObsolete);
        Assert.True(list.HasStatusFilter);
    }

    [Fact]
    public async Task The_flag_filter_lists_only_flagged_documents()
    {
        var (list, tree, _) = await CreateAsync();
        var file = Path.Combine(_temp, "Sniplake", "projects", "Alpha", "notes", "old.md");
        File.WriteAllText(file, "---\n_title: Old note\n_flagged: true\n---\nText");
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");

        list.OnlyFlagged = true;
        await list.RefreshAsync();

        Assert.Equal(["Old note"], list.Items.Select(item => item.Title));
    }

    [Fact]
    public async Task Without_a_folder_the_list_asks_for_one()
    {
        var (list, _, _) = await CreateAsync();

        await list.RefreshAsync();

        Assert.Empty(list.Items);
        Assert.False(string.IsNullOrEmpty(list.EmptyText));
    }

    [Fact]
    public async Task A_folder_lists_only_the_documents_lying_directly_in_it_newest_first()
    {
        var (list, tree, _) = await CreateAsync();
        File.WriteAllText(Path.Combine(_temp, "Sniplake", "projects", "Alpha", "notes", "Topic", "sub.md"), "---\n_title: Sub note\n---\nText");
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");

        await list.RefreshAsync();

        Assert.Equal(["New note", "Deep note", "Old note"], list.Items.Select(item => item.Title)); // not the one of the subfolder
        Assert.Equal(string.Empty, list.EmptyText);

        tree.SelectedNode = tree.AllNodes().Single(node => node.Path == "Alpha/notes/Topic");
        await list.RefreshAsync();
        Assert.Equal(["Sub note"], list.Items.Select(item => item.Title));
    }

    [Fact]
    public async Task The_project_node_lists_no_documents_and_a_folder_lists_them_with_the_status()
    {
        var (list, tree, _) = await CreateAsync();
        tree.SelectedNode = tree.Roots[0].Children[0];

        await list.RefreshAsync();

        Assert.Empty(list.Items); // the documents of a project are in its folders and under "General", not in the project node
        Assert.False(string.IsNullOrEmpty(list.EmptyText));

        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");
        await list.RefreshAsync();

        Assert.NotEmpty(list.Items);
        var done = list.Items.Single(item => item.Title == "New note");
        Assert.Equal(DocumentStatus.Done, done.Status);
        Assert.False(string.IsNullOrEmpty(done.StatusText));
        Assert.Equal(DocumentStatus.Draft, list.Items.Single(item => item.Title == "Old note").Status);
    }

    [Fact]
    public async Task Empty_folder_says_so()
    {
        var (list, tree, _) = await CreateAsync();
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/analysis");
        File.Delete(Path.Combine(_temp, "Sniplake", "projects", "Alpha", "analysis", "a.md"));

        await list.RefreshAsync();

        Assert.Empty(list.Items);
        Assert.False(string.IsNullOrEmpty(list.EmptyText));
    }

    [Fact]
    public async Task Rows_carry_the_preview_the_status_and_the_topic_for_the_denser_views()
    {
        var (list, tree, _) = await CreateAsync();
        tree.Select("Alpha/notes");
        await list.RefreshAsync();

        var done = list.Items.Single(item => item.Title == "New note");
        Assert.Equal("Text", done.Preview);
        Assert.True(done.IsDone);
        Assert.False(done.IsDraft);
        Assert.True(list.Items.Single(item => item.Title == "Old note").IsDraft);
    }

    [Fact]
    public async Task The_density_comes_from_the_settings_and_a_change_is_saved_there()
    {
        var (list, tree, _) = await CreateAsync();
        Assert.Equal(1, list.ListViewMode); // medium unless the settings say otherwise
        Assert.True(list.IsMediumView);
        tree.Select("Alpha/notes");
        await list.RefreshAsync();

        list.ListViewMode = 2;
        Assert.True(list.IsFullView);
        Assert.True(list.ShowPreviewLine);
        list.ListViewMode = 0;
        Assert.False(list.ShowPreviewLine);

        var settings = new SettingsService(Path.Combine(_temp, "config", "settings.json"));
        for (var attempt = 0; attempt < 250 && (await settings.LoadAsync()).ListViewMode != 0; attempt++)
        {
            await Task.Delay(20); // the save runs in the background
        }

        Assert.Equal(0, (await settings.LoadAsync()).ListViewMode);
    }

    [Fact]
    public async Task The_projects_node_lists_no_documents_and_says_where_they_are()
    {
        var (list, tree, _) = await CreateAsync();
        tree.SelectedNode = tree.Roots[0];

        await list.RefreshAsync();

        Assert.True(tree.SelectedNode.IsProjectsRoot);
        Assert.Empty(list.Items);
        Assert.False(string.IsNullOrEmpty(list.EmptyText));
        Assert.NotEqual(Sniplake.Core.Localization.Loc.T("documents.empty"), list.EmptyText);
    }

    [Fact]
    public async Task Going_to_another_section_and_back_keeps_the_chosen_folder_and_document()
    {
        var (list, tree, navigation) = await CreateAsync();
        tree.SelectedNode = tree.Roots[0].Children[0].Children.Single(node => node.Path == "Alpha/notes");
        await list.RefreshAsync();
        list.SelectedItem = list.Items.Single(item => item.Title == "New note");

        // The tree view empties its selection (and the list view its own) when the folders go away; that happens before the list
        // hears about the new section.
        tree.Roots.CollectionChanged += (_, _) =>
        {
            if (tree.Roots.Count == 0)
            {
                tree.SelectedNode = null;
                list.SelectedItem = null;
            }
        };
        navigation.Select(MainSection.Search);
        await tree.RefreshAsync();
        Assert.Null(tree.SelectedNode);
        Assert.Null(list.SelectedItem);

        navigation.Select(MainSection.Projects);
        await tree.RefreshAsync();
        await list.RefreshAsync();

        Assert.Equal("Alpha/notes", tree.SelectedNode?.Path);
        Assert.Equal("New note", list.SelectedItem?.Title);
    }

    [Fact]
    public async Task Going_to_another_section_and_back_keeps_the_open_and_closed_folders()
    {
        var (_, tree, navigation) = await CreateAsync();
        var project = tree.Roots[0].Children[0];
        Assert.True(tree.Roots[0].IsExpanded);
        project.IsExpanded = true;
        project.Children.Single(node => node.Path == "Alpha/notes").IsExpanded = true;
        project.Children.Single(node => node.Path == "Alpha/analysis").IsExpanded = false;

        navigation.Select(MainSection.Search);
        await tree.RefreshAsync();
        navigation.Select(MainSection.Projects);
        await tree.RefreshAsync();

        project = tree.Roots[0].Children[0];
        Assert.True(tree.Roots[0].IsExpanded);
        Assert.True(project.IsExpanded);
        Assert.True(project.Children.Single(node => node.Path == "Alpha/notes").IsExpanded);
        Assert.False(project.Children.Single(node => node.Path == "Alpha/analysis").IsExpanded);
    }

    [Fact]
    public async Task The_virtual_nodes_list_the_general_documents_and_the_ones_that_are_out_by_purpose()
    {
        var (list, tree, _) = await CreateAsync();
        var project = Path.Combine(_temp, "Sniplake", "projects", "Alpha");
        File.WriteAllText(Path.Combine(project, "loose.md"), "---\n_title: Loose note\n---\nText");
        File.WriteAllText(Path.Combine(project, "notes", "review.md"),
            "---\n_title: To review\n_status: out\n_outFor: Review\n_outReturn: true\n---\nText");
        File.WriteAllText(Path.Combine(project, "analysis", "plain.md"),
            "---\n_title: Plain out\n_status: out\n_outReturn: true\n---\nText");
        File.WriteAllText(Path.Combine(project, "analysis", "gone.md"), "---\n_title: Gone\n_status: out\n---\nText");
        await tree.RefreshAsync();

        var alpha = tree.Roots[0].Children[0];
        Assert.Equal(FolderNodeKind.Unsorted, alpha.Children[0].Kind);
        Assert.Equal(1, alpha.Children[0].DocumentCount);
        var outNode = alpha.Children.Single(node => node.Kind == FolderNodeKind.Out);
        Assert.Equal(2, outNode.DocumentCount); // the one that went for good is closed
        Assert.Equal(["Review", "No purpose"], outNode.Children.Select(node => node.Title));
        Assert.False(outNode.CanCreateDocumentIn);
        Assert.All(alpha.Children.Where(node => node.IsVirtual), node => Assert.False(node.CanRename || node.CanDelete || node.CanMove));

        tree.SelectedNode = alpha.Children[0];
        await list.RefreshAsync();
        Assert.Equal(["Loose note"], list.Items.Select(item => item.Title));

        tree.SelectedNode = outNode;
        await list.RefreshAsync(); // the default filter would hide what is out: the view does not use it
        Assert.Equal(["Plain out", "To review"], list.Items.Select(item => item.Title).Order());
        Assert.False(list.CanCreate);

        tree.SelectedNode = outNode.Children[0];
        await list.RefreshAsync();
        Assert.Equal(["To review"], list.Items.Select(item => item.Title));
    }
}
