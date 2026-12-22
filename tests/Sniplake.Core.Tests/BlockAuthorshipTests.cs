using Sniplake.Core.Markdown;

namespace Sniplake.Core.Tests;

public class BlockAuthorshipTests
{
    private static AuthorshipOwner Owner(AuthorshipSource source, string name, string version) =>
        new(source, name, version, new DateTime(2026, 12, 14, 9, 0, 0));

    private static readonly AuthorshipOwner Human = Owner(AuthorshipSource.User, "Dalibor", "v1");
    private static readonly AuthorshipOwner Claude = Owner(AuthorshipSource.Mcp, "Claude", "v2");
    private static readonly AuthorshipOwner Cursor = Owner(AuthorshipSource.Mcp, "Cursor", "v3");

    private static string[] Authors(AuthorshipResult result) => result.Blocks.Select(b => b.Owner.Name).ToArray();

    [Fact]
    public void Splits_into_blocks_and_cuts_lists_into_items()
    {
        var text = "# Title\n\nA paragraph\nover two lines.\n\n- one\n- two\n\n```cs\nvar a = 1;\n\nvar b = 2;\n```\n\n| a | b |\n|---|---|\n| 1 | 2 |\n";

        var pieces = MarkdownBlockSplitter.Split(text);

        Assert.Equal(6, pieces.Count); // heading, paragraph, two items, one code block (blank line inside), one table
        Assert.Contains("var b = 2;", pieces[4]);
        Assert.StartsWith("- one", pieces[2]);
    }

    [Fact]
    public void First_state_belongs_to_its_author()
    {
        var blocks = BlockAuthorshipCalculator.Apply(null, "# T\n\nOne.\n\nTwo.", Human);

        Assert.Equal(["Dalibor", "Dalibor", "Dalibor"], Authors(blocks));
    }

    [Fact]
    public void Unchanged_block_keeps_author_and_new_block_gets_the_new_one()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "# T\n\nOne.", Human);

        var second = BlockAuthorshipCalculator.Apply(first, "# T\n\nOne.\n\nTwo.", Claude);

        Assert.Equal(["Dalibor", "Dalibor", "Claude"], Authors(second));
        Assert.Equal("v1", second.Blocks[0].Owner.VersionId);
        Assert.Equal("v2", second.Blocks[2].Owner.VersionId);
    }

    [Fact]
    public void Changed_block_goes_to_the_author_of_the_change()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "# T\n\nOne.\n\nTwo.\n\nThree.", Human);

        var second = BlockAuthorshipCalculator.Apply(first, "# T\n\nOne.\n\nTwo, reworded.\n\nThree.", Cursor);

        Assert.Equal(["Dalibor", "Dalibor", "Cursor", "Dalibor"], Authors(second));
    }

    [Fact]
    public void Insert_in_the_middle_and_delete_do_not_disturb_the_others()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "A.\n\nB.\n\nC.", Human);
        var second = BlockAuthorshipCalculator.Apply(first, "A.\n\nX.\n\nB.\n\nC.", Claude);
        var third = BlockAuthorshipCalculator.Apply(second, "A.\n\nX.\n\nC.", Cursor);

        Assert.Equal(["Dalibor", "Claude", "Dalibor"], Authors(third));
    }

    [Fact]
    public void Whitespace_only_changes_do_not_change_the_author()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "Some   words here.  \n\nNext.", Human);

        var second = BlockAuthorshipCalculator.Apply(first, "Some words here.\r\n\r\n\r\nNext.", Claude);

        Assert.Equal(["Dalibor", "Dalibor"], Authors(second));
    }

    [Fact]
    public void Editing_one_list_item_changes_only_that_item()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "- a\n- b\n- c", Human);

        var second = BlockAuthorshipCalculator.Apply(first, "- a\n- b, better\n- c", Claude);

        Assert.Equal(["Dalibor", "Claude", "Dalibor"], Authors(second));
    }

    [Fact]
    public void Identical_blocks_are_matched_in_order()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "---\n\nText.\n\n---", Human);

        var second = BlockAuthorshipCalculator.Apply(first, "---\n\nText.\n\n---\n\nMore.\n\n---", Claude);

        Assert.Equal(["Dalibor", "Dalibor", "Dalibor", "Claude", "Claude"], Authors(second));
    }

    [Fact]
    public void Empty_text_has_no_blocks()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "A.", Human);

        Assert.Empty(BlockAuthorshipCalculator.Apply(first, string.Empty, Claude).Blocks);
    }

    [Fact]
    public void Words_are_counted_per_block()
    {
        var blocks = BlockAuthorshipCalculator.Apply(null, "One two three.\n\nFour.", Human);

        Assert.Equal([3, 1], blocks.Blocks.Select(b => b.Words).ToArray());
    }

    [Fact]
    public void Author_key_tells_authors_apart_by_source_and_name()
    {
        Assert.NotEqual(Claude.AuthorKey, Cursor.AuthorKey);
        Assert.NotEqual(Human.AuthorKey, Owner(AuthorshipSource.Mcp, "Dalibor", "x").AuthorKey);
        Assert.Equal(
            Owner(AuthorshipSource.External, "a", "1").AuthorKey,
            Owner(AuthorshipSource.External, "b", "2").AuthorKey);
    }

    [Fact]
    public void A_reworded_block_remembers_what_it_said_and_leaves_no_ghost()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "Intro.\n\nThe export takes three seconds on a big document.\n\nEnd.", Human);

        var second = BlockAuthorshipCalculator.Apply(first, "Intro.\n\nThe export takes under three seconds on a big document.\n\nEnd.", Claude);

        Assert.Empty(second.Ghosts);
        Assert.Equal("The export takes three seconds on a big document.", second.Blocks[1].Previous);
        Assert.Equal("Claude", second.Blocks[1].Owner.Name);
        Assert.Null(second.Blocks[0].Previous);
    }

    [Fact]
    public void A_deleted_block_becomes_a_ghost_anchored_to_the_block_before_it()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "A.\n\nSomething entirely unrelated goes here.\n\nC.", Human);

        var second = BlockAuthorshipCalculator.Apply(first, "A.\n\nC.", Claude);

        var ghost = Assert.Single(second.Ghosts);
        Assert.Equal("Something entirely unrelated goes here.", ghost.Text);
        Assert.Equal("Dalibor", ghost.Author.Name);
        Assert.Equal("Claude", ghost.DeletedBy.Name);
        Assert.Equal(second.Blocks[0].Id, ghost.AnchorId);
    }

    [Fact]
    public void A_ghost_at_the_start_has_no_anchor_and_follows_its_block_when_that_is_reworded()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "Old opening paragraph here.\n\nSecond block with some words.", Human);
        var second = BlockAuthorshipCalculator.Apply(first, "Second block with some words.", Claude);
        Assert.Null(Assert.Single(second.Ghosts).AnchorId);

        var third = BlockAuthorshipCalculator.Apply(second, "Heading.\n\nSecond block with some more words.", Cursor);

        Assert.Null(Assert.Single(third.Ghosts).AnchorId); // still at the start
        var again = BlockAuthorshipCalculator.Apply(third, "Heading.", Cursor);
        var after = Assert.Single(again.Ghosts.Where(g => g.Text.StartsWith("Second")).ToList());
        Assert.Equal(again.Blocks[0].Id, after.AnchorId);
    }

    [Fact]
    public void Text_that_comes_back_is_not_shown_as_deleted()
    {
        var first = BlockAuthorshipCalculator.Apply(null, "A.\n\nMoved block of text.\n\nC.\n\nD.", Human);

        var second = BlockAuthorshipCalculator.Apply(first, "A.\n\nC.\n\nD.\n\nMoved block of text.", Claude);

        Assert.Empty(second.Ghosts);
    }

    [Fact]
    public void Ghosts_are_limited_in_number()
    {
        var text = string.Join("\n\n", Enumerable.Range(0, 150).Select(i => $"Block number {i} with unique words w{i}x."));
        var first = BlockAuthorshipCalculator.Apply(null, text, Human);

        var second = BlockAuthorshipCalculator.Apply(first, "Only this remains.", Claude);

        Assert.Equal(100, second.Ghosts.Count);
    }

    [Fact]
    public void Preview_puts_deleted_blocks_back_where_they_were()
    {
        var text = "First.\n\n- one\n- three\n\nLast.";
        var marks = new[]
        {
            new BlockMark("#000000", "t", "k", "v"), new BlockMark("#000000", "t", "k", "v"),
            new BlockMark("#000000", "t", "k", "v"), new BlockMark("#000000", "t", "k", "v"),
        };
        var ghosts = new[]
        {
            new GhostMark("A deleted paragraph.", 0, "gone", "v9"),
            new GhostMark("- two", 1, "gone too", null),
        };

        var html = new MarkdownHtmlRenderer().RenderBody(text, marks: marks, ghosts: ghosts);

        var order = new[] { "First.", "A deleted paragraph.", ">one<", ">two<", ">three<", "Last." }.Select(x => html.IndexOf(x, StringComparison.Ordinal)).ToArray();
        Assert.All(order, i => Assert.True(i >= 0, html));
        Assert.Equal(order.OrderBy(i => i), order);
        Assert.Contains("class=\"au ghost\"", html);
        Assert.Contains("data-v=\"v9\"", html);
    }

    [Fact]
    public void Preview_marks_the_blocks_when_their_number_matches()
    {
        var text = "# T\n\n- a\n- b\n\n```cs\nx\n```";
        var marks = new[]
        {
            new BlockMark("#2f6fde", "h", "User:Dalibor", "v1"),
            new BlockMark("#d9733b", "a", "Mcp:Claude", "v2"),
            new BlockMark("#d9733b", "b", "Mcp:Claude", "v2"),
            new BlockMark("#1f9d6b", "code", "Mcp:Cursor", "v3"),
        };

        var html = new MarkdownHtmlRenderer().RenderBody(text, marks: marks);

        Assert.Contains("class=\"au\" style=\"--au:#2f6fde\"", html);
        Assert.Contains("<li class=\"au\"", html);
        Assert.Contains("data-v=\"v3\"", html);
        Assert.Contains("<div class=\"language-cs au\"", html); // the code block is wrapped
    }

    [Fact]
    public void Preview_ignores_marks_made_for_another_text()
    {
        var html = new MarkdownHtmlRenderer().RenderBody("One.\n\nTwo.", marks: [new BlockMark("#000000", "t", "k", "v")]);

        Assert.DoesNotContain("class=\"au\"", html);
    }
}
