using Sniplake.Core.Markdown;
using Xunit;

namespace Sniplake.Core.Tests;

public class MarkdownOutlineTests
{
    [Fact]
    public void Lists_headings_with_level_line_and_offset()
    {
        var text = "# One\n\ntext\n\n## Two\n\n### Three\n";

        var headings = MarkdownOutline.Parse(text);

        Assert.Equal([1, 2, 3], headings.Select(h => h.Level));
        Assert.Equal(["One", "Two", "Three"], headings.Select(h => h.Text));
        Assert.Equal([0, 4, 6], headings.Select(h => h.Line));
        Assert.Equal([0, 1, 2], headings.Select(h => h.Index));
        Assert.All(headings, h => Assert.Equal('#', text[h.Offset]));
    }

    [Fact]
    public void Headings_inside_fenced_code_are_ignored()
    {
        var headings = MarkdownOutline.Parse("# Real\n\n```bash\n# comment\n```\n\n## After\n");

        Assert.Equal(["Real", "After"], headings.Select(h => h.Text));
    }

    [Fact]
    public void Heading_text_has_no_markup()
    {
        var headings = MarkdownOutline.Parse("## A *fine* [link](http://x.y) and `code`\n");

        Assert.Equal("A fine link and code", Assert.Single(headings).Text);
    }

    [Fact]
    public void Setext_headings_are_included()
    {
        var headings = MarkdownOutline.Parse("Title\n=====\n\nSub\n---\n");

        Assert.Equal([1, 2], headings.Select(h => h.Level));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n")]
    [InlineData("just text")]
    public void Text_without_headings_gives_an_empty_list(string text)
    {
        Assert.Empty(MarkdownOutline.Parse(text));
    }
}
