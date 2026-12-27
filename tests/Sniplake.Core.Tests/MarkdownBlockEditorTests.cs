using Sniplake.Core.Markdown;

namespace Sniplake.Core.Tests;

public class MarkdownBlockEditorTests
{
    private const string Doc = "# Title\n\nFirst paragraph.\n\n- one\n- two\n- three\n\nLast paragraph.\n";

    [Fact]
    public void GetText_returns_the_piece()
    {
        Assert.Equal("# Title", MarkdownBlockEditor.GetText(Doc, 0));
        Assert.Equal("- two", MarkdownBlockEditor.GetText(Doc, 3));
        Assert.Null(MarkdownBlockEditor.GetText(Doc, 99));
        Assert.Null(MarkdownBlockEditor.GetText(Doc, -1));
    }

    [Fact]
    public void Replace_changes_only_that_piece()
    {
        Assert.Equal("# Title\n\nChanged.\n\n- one\n- two\n- three\n\nLast paragraph.\n", MarkdownBlockEditor.Replace(Doc, 1, "Changed."));
        Assert.Equal("# Title\n\nFirst paragraph.\n\n- one\n- 2\n- three\n\nLast paragraph.\n", MarkdownBlockEditor.Replace(Doc, 3, "- 2"));
    }

    [Fact]
    public void Replace_keeps_the_line_breaks_of_the_document()
    {
        var crlf = "A\r\n\r\nB\r\n";
        Assert.Equal("A\r\n\r\nline1\r\nline2\r\n", MarkdownBlockEditor.Replace(crlf, 1, "line1\nline2"));
    }

    [Fact]
    public void Replace_with_empty_text_deletes()
    {
        Assert.Equal(MarkdownBlockEditor.Delete(Doc, 1), MarkdownBlockEditor.Replace(Doc, 1, "  "));
    }

    [Fact]
    public void Delete_removes_a_block_and_its_blank_line()
    {
        Assert.Equal("# Title\n\n- one\n- two\n- three\n\nLast paragraph.\n", MarkdownBlockEditor.Delete(Doc, 1));
    }

    [Fact]
    public void Delete_removes_one_list_item()
    {
        Assert.Equal("# Title\n\nFirst paragraph.\n\n- one\n- three\n\nLast paragraph.\n", MarkdownBlockEditor.Delete(Doc, 3));
    }

    [Fact]
    public void Delete_of_the_last_piece_leaves_no_dangling_blank_lines()
    {
        Assert.Equal("# Title\n\nFirst paragraph.\n\n- one\n- two\n- three\n", MarkdownBlockEditor.Delete(Doc, 5));
    }

    [Fact]
    public void Delete_of_the_only_piece_gives_an_empty_text()
    {
        Assert.Equal(string.Empty, MarkdownBlockEditor.Delete("Only.\n", 0));
    }

    [Fact]
    public void Insert_puts_a_block_between_pieces()
    {
        Assert.Equal("# Title\n\n## New\n\nFirst paragraph.\n\n- one\n- two\n- three\n\nLast paragraph.\n",
            MarkdownBlockEditor.Insert(Doc, 0, "## New"));
    }

    [Fact]
    public void Insert_at_the_end_and_at_the_start()
    {
        Assert.Equal(Doc + "\nTail.\n", MarkdownBlockEditor.Insert(Doc, 5, "Tail."));
        Assert.Equal("Head.\n\n" + Doc, MarkdownBlockEditor.Insert(Doc, -1, "Head."));
        Assert.Equal("Only.\n", MarkdownBlockEditor.Insert(string.Empty, -1, "Only."));
    }

    [Fact]
    public void Append_fills_an_empty_document_and_goes_after_the_last_piece()
    {
        Assert.Equal("# Pasted\n\nText.\n", MarkdownBlockEditor.Append(string.Empty, "# Pasted\n\nText."));
        Assert.Equal(Doc + "\nTail.\n", MarkdownBlockEditor.Append(Doc, "Tail."));
        Assert.Null(MarkdownBlockEditor.Append(Doc, "  "));
    }

    [Fact]
    public void Insert_of_a_list_item_after_an_item_makes_the_next_item()
    {
        Assert.Equal("# Title\n\nFirst paragraph.\n\n- one\n- new\n- two\n- three\n\nLast paragraph.\n", MarkdownBlockEditor.Insert(Doc, 2, "- new"));
    }

    [Fact]
    public void Insert_of_another_block_after_an_item_goes_after_the_whole_list()
    {
        Assert.Equal("# Title\n\nFirst paragraph.\n\n- one\n- two\n- three\n\n---\n\nLast paragraph.\n", MarkdownBlockEditor.Insert(Doc, 2, "---"));
    }

    [Fact]
    public void Wrong_index_gives_null()
    {
        Assert.Null(MarkdownBlockEditor.Replace(Doc, 42, "x"));
        Assert.Null(MarkdownBlockEditor.Delete(Doc, 42));
        Assert.Null(MarkdownBlockEditor.Insert(Doc, 42, "x"));
    }

    [Fact]
    public void Every_template_is_a_block_of_its_own_kind()
    {
        foreach (var kind in MarkdownBlockTemplates.All)
        {
            Assert.False(string.IsNullOrEmpty(MarkdownBlockTemplates.For(kind)) && kind != MarkdownBlockKind.Paragraph);
        }
    }
}

public class MarkdownBlockMenuTests
{
    [Fact]
    public void NoteToAi_IsTheFirstItemOfTheMenuAndAppearsOnce()
    {
        Assert.Equal(MarkdownBlockKind.NoteToAi, MarkdownBlockTemplates.All[0]);
        Assert.Single(MarkdownBlockTemplates.All, k => k == MarkdownBlockKind.NoteToAi);
        Assert.Equal(Enum.GetValues<MarkdownBlockKind>().Length, MarkdownBlockTemplates.All.Count);
    }

    [Fact]
    public void NoteToAi_StartsAsTheGitHubAlertForm()
    {
        Assert.Equal("> [!TOAI]\n> ", MarkdownBlockTemplates.For(MarkdownBlockKind.NoteToAi));
        Assert.Equal("sparkle", MarkdownBlockTemplates.IconName(MarkdownBlockKind.NoteToAi));
    }
}

public class MarkdownBlockEditPageTests
{
    [Fact]
    public void Page_numbers_the_pieces_and_carries_the_edit_script()
    {
        var html = new MarkdownHtmlRenderer().RenderPage("# T\n\ntext\n\n- a\n- b\n", blockEdit: new BlockEditLabels("Edit", "Delete", "Add"));

        Assert.Contains("data-i=\"0\"", html);
        Assert.Contains("data-i=\"3\"", html); // heading, paragraph, two list items
        Assert.DoesNotContain("data-i=\"4\"", html);
        Assert.Contains(MarkdownHtmlRenderer.BlockMessagePrefix, html);
        Assert.Contains("\"Delete\"", html);
    }

    [Fact]
    public void Page_without_block_edit_has_no_numbers()
    {
        var html = new MarkdownHtmlRenderer().RenderPage("# T\n\ntext\n");

        Assert.DoesNotContain("data-i=", html);
        Assert.DoesNotContain("bebar", html);
    }

    [Theory]
    [InlineData("A\n\nB\n\nC\n", "A\n\nB\n\nC\n", 1)] // nothing changed
    [InlineData("A\n\nB\n\nC\n", "A\n\nNew\n\nB\n\nC\n", 2)] // a block was added above
    [InlineData("A\n\nB\n\nC\n", "B\n\nC\n", 0)] // a block above was deleted
    [InlineData("A\n\nB\nb\n\nC\n", "New\r\n\r\nA\r\n\r\nB\r\nb\r\n", 2)] // other line breaks
    [InlineData("A\n\nB\n\nC\n", "A\n\nB changed\n\nC\n", null)]
    [InlineData("A\n\nB\n\nC\n", "A\n\nC\n", null)]
    [InlineData("A\n\nB\n\nC\n", "B\n\nA\n\nB\n", null)] // two of them now
    [InlineData("A\n\nB\n\nB\n", "A\n\nB\n", null)] // two of them before
    [InlineData("A\n\nB\n\nB\n", "A\n\nB\n\nB\n", 1)] // the same text twice, but nothing changed
    public void Locate_finds_the_block_after_the_text_changed(string seen, string current, int? expected) =>
        Assert.Equal(expected, MarkdownBlockEditor.Locate(seen, 1, current));

    [Fact]
    public void Locate_refuses_a_wrong_index()
    {
        Assert.Null(MarkdownBlockEditor.Locate("A\n", -1, "A\n"));
        Assert.Null(MarkdownBlockEditor.Locate("A\n", 1, "A\n"));
    }
}
