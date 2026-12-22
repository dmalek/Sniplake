using Sniplake.Core.Markdown;
using Sniplake.ViewModels.Editor;

namespace Sniplake.ViewModels.Tests;

public class AuthorshipPresenterTests
{
    private static AuthorshipBlock Block(AuthorshipSource source, string name, int words, string version = "v") =>
        new("text", "text", words, new AuthorshipOwner(source, name, version, new DateTime(2026, 12, 20, 13, 58, 0)));

    private static AuthorshipResult Of(IReadOnlyList<AuthorshipBlock> blocks) => new(blocks, []);

    [Fact]
    public void Each_ai_client_has_its_own_colour_and_the_user_is_always_the_same()
    {
        var blocks = new[]
        {
            Block(AuthorshipSource.User, "Dalibor", 10),
            Block(AuthorshipSource.Mcp, "Cursor", 10),
            Block(AuthorshipSource.Mcp, "Claude", 10),
        };

        var presentation = AuthorshipPresenter.Present(Of(blocks));

        Assert.Equal(3, presentation.Marks.Count);
        Assert.Equal(3, presentation.Marks.Select(m => m.Color).Distinct().Count());
        Assert.Equal("#2f6fde", presentation.Marks[0].Color);
        // the colour of a client does not depend on the order of the blocks
        var reordered = AuthorshipPresenter.Present(Of([blocks[2], blocks[1]]));
        Assert.Equal(presentation.Marks[2].Color, reordered.Marks[0].Color);
    }

    [Fact]
    public void Legend_gives_the_share_of_the_text_per_author_with_the_user_first()
    {
        var blocks = new[]
        {
            Block(AuthorshipSource.Mcp, "Claude", 30),
            Block(AuthorshipSource.User, "Dalibor", 10),
            Block(AuthorshipSource.Mcp, "Claude", 60),
        };

        var legend = AuthorshipPresenter.Present(Of(blocks)).Legend;

        Assert.Equal(2, legend.Count);
        Assert.Equal("User:Dalibor", legend[0].Key);
        Assert.Contains("10", legend[0].Share);
        Assert.Contains("90", legend[1].Share);
        Assert.Contains("2", legend[1].Share); // two blocks
    }

    [Fact]
    public void Hidden_authors_stay_hidden_after_the_legend_is_built_again()
    {
        var blocks = new[] { Block(AuthorshipSource.User, "Dalibor", 5), Block(AuthorshipSource.Mcp, "Claude", 5) };

        var legend = AuthorshipPresenter.Present(Of(blocks), ["Mcp:Claude"]).Legend;

        Assert.False(legend.Single(i => i.Key == "User:Dalibor").IsHidden);
        Assert.True(legend.Single(i => i.Key == "Mcp:Claude").IsHidden);
    }

    [Fact]
    public void Blocks_that_nobody_is_to_blame_for_are_grey_and_carry_their_version()
    {
        var presentation = AuthorshipPresenter.Present(Of([Block(AuthorshipSource.BeforeHistory, "", 3, "ver-1")]));

        Assert.Equal("ver-1", presentation.Marks[0].VersionId);
        Assert.Equal("#b4bac6", presentation.Marks[0].Color);
    }

    [Fact]
    public void Deleted_blocks_become_ghosts_placed_after_their_anchor_and_reworded_ones_say_what_they_were()
    {
        var owner = new AuthorshipOwner(AuthorshipSource.User, "Dalibor", "v1", null);
        var first = BlockAuthorshipCalculator.Apply(null, "Intro.\n\nThe old wording of this block.\n\nDeleted paragraph with unique words.", owner);
        var claude = new AuthorshipOwner(AuthorshipSource.Mcp, "Claude", "v2", null);
        var second = BlockAuthorshipCalculator.Apply(first, "Intro.\n\nThe new wording of this block.", claude);

        var presentation = AuthorshipPresenter.Present(second);

        Assert.Contains("old wording", presentation.Marks[1].Tip);
        var ghost = Assert.Single(presentation.Ghosts);
        Assert.Equal(1, ghost.AfterIndex);
        Assert.Equal("v2", ghost.VersionId);
        Assert.Contains("Claude", ghost.Tip);
    }

    [Fact]
    public void Empty_document_has_no_marks_and_no_legend()
    {
        var presentation = AuthorshipPresenter.Present(Of([]));

        Assert.Empty(presentation.Marks);
        Assert.Empty(presentation.Legend);
    }
}
