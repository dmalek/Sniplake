using Sniplake.Core.Models;
using Sniplake.ViewModels.Folders;

namespace Sniplake.ViewModels.Tests;

public class FolderTreeBuilderTests
{
    [Fact]
    public void A_project_shows_every_folder_below_it_as_a_plain_folder_at_any_depth()
    {
        var roots = FolderTreeBuilder.BuildProjects(["P", "P/analysis", "P/notes", "P/notes/sub", "P/notes/sub/deep", "P/other"]);

        var project = Assert.Single(roots);
        Assert.Equal(FolderNodeKind.Project, project.Kind);
        Assert.Equal(["P/analysis", "P/notes", "P/other"], project.Children.Select(node => node.Path));
        Assert.All(project.Children, node => Assert.Equal(FolderNodeKind.Folder, node.Kind));
        var deep = project.Children[1].Children.Single().Children.Single();
        Assert.Equal("deep", deep.Title);
        Assert.Equal("folder", deep.Icon);
        Assert.True(deep.CanRename && deep.CanMove && deep.CanDelete && deep.CanCreateFolderIn);
        Assert.True(project.CanCreateFolderIn);
    }

    [Fact]
    public void The_focus_marks_the_project_and_the_narrowed_folder()
    {
        var roots = FolderTreeBuilder.BuildProjects(["P", "P/a", "P/a/b", "Q", "Q/c"]);

        FolderTreeBuilder.ApplyFocus(roots, "P", "P/a/b");

        var p = roots[0];
        Assert.True(p.IsMcpFocus && p.HasMcpScope);
        Assert.True(p.Children[0].IsMcpScopePath);
        Assert.True(p.Children[0].Children[0].IsMcpScope);
        Assert.True(p.Children[0].CanSetScope);
        Assert.False(roots[1].Children[0].CanSetScope); // another project than the locked one
    }

    [Fact]
    public void Each_node_counts_only_the_documents_directly_in_it_and_the_closed_ones_are_left_out()
    {
        var roots = FolderTreeBuilder.BuildProjects(["P", "P/notes", "P/notes/sub"]);
        var obsolete = new Document { FolderPath = "P/notes" };
        DocumentStatusField.Set(obsolete, DocumentStatus.Obsolete);
        Document[] documents =
        [
            new() { FolderPath = "P/notes" },
            new() { FolderPath = "P/notes" },
            new() { FolderPath = "P/notes/sub" },
            obsolete,
        ];

        FolderTreeBuilder.CountDocuments(roots, documents);

        var folder = roots[0].Children[0];
        Assert.Equal(0, roots[0].DocumentCount);
        Assert.Equal(string.Empty, roots[0].CountText);
        Assert.Equal(2, folder.DocumentCount);
        Assert.Equal("2", folder.CountText);
        Assert.Equal(1, folder.Children[0].DocumentCount);
    }
}
