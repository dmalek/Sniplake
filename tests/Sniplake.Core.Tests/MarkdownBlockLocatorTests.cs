using Sniplake.Core.Markdown;
using Xunit;

namespace Sniplake.Core.Tests;

public class MarkdownBlockLocatorTests
{
    private const string Text = "# Title\n\nFirst paragraph\nsecond line\n\n- a\n- b\n\n```mermaid\ngraph TD\n\nA-->B\n```\n\nLast one\n";

    [Theory]
    [InlineData("# Title", 0)]
    [InlineData("# Title", 4)]
    [InlineData("First paragraph\nsecond line", 12)]
    public void Finds_the_block_containing_the_caret(string expected, int caret)
    {
        Assert.Equal(expected, MarkdownBlockLocator.Find(Text, caret));
    }

    [Fact]
    public void A_list_is_one_block()
    {
        var caret = Text.IndexOf("- b", StringComparison.Ordinal);

        Assert.Equal("- a\n- b", MarkdownBlockLocator.Find(Text, caret));
    }

    [Fact]
    public void Fenced_code_with_a_blank_line_inside_is_one_block()
    {
        var caret = Text.IndexOf("A-->B", StringComparison.Ordinal);

        Assert.Equal("```mermaid\ngraph TD\n\nA-->B\n```", MarkdownBlockLocator.Find(Text, caret));
    }

    [Fact]
    public void Caret_on_a_blank_line_uses_the_block_before()
    {
        var caret = Text.IndexOf("\n\nFirst", StringComparison.Ordinal) + 1; // the blank line after the title

        Assert.Equal("# Title", MarkdownBlockLocator.Find(Text, caret));
    }

    [Fact]
    public void Caret_at_the_very_end_uses_the_last_block()
    {
        Assert.Equal("Last one", MarkdownBlockLocator.Find(Text, Text.Length));
    }

    [Fact]
    public void Selection_wins_over_the_block()
    {
        var start = Text.IndexOf("second", StringComparison.Ordinal);

        Assert.Equal("second", MarkdownBlockLocator.Find(Text, start, 6));
    }

    [Fact]
    public void Works_with_crlf_line_endings()
    {
        var text = "# T\r\n\r\npara one\r\npara two\r\n";

        Assert.Equal("para one\r\npara two", MarkdownBlockLocator.Find(text, text.IndexOf("two", StringComparison.Ordinal)));
    }

    [Fact]
    public void Reference_link_definitions_are_appended()
    {
        var text = "See [the docs][d].\n\nOther text\n\n[d]: https://example.com/docs\n";

        var segment = MarkdownBlockLocator.Find(text, 0);

        Assert.StartsWith("See [the docs][d].", segment);
        Assert.Contains("[d]: https://example.com/docs", segment);
    }

    [Fact]
    public void Footnote_definitions_are_not_appended_as_links()
    {
        var text = "Some text[^1].\n\nOther text\n\n[^1]: A footnote.\n[^2]: Another one.\n";

        var segment = MarkdownBlockLocator.Find(text, 0);

        Assert.Equal("Some text[^1].", segment);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\n")]
    public void Empty_text_has_nothing_to_show(string text)
    {
        Assert.Null(MarkdownBlockLocator.Find(text, 0));
    }
}
