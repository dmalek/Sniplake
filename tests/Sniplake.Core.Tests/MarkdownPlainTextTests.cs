using Sniplake.Core.Markdown;

namespace Sniplake.Core.Tests;

public class MarkdownPlainTextTests
{
    [Theory]
    [InlineData("### Naslov", "Naslov")]
    [InlineData("# Title ", "Title")]
    [InlineData("- [x] Done **task**", "Done task")]
    [InlineData("> * quoted _text_", "quoted text")]
    [InlineData("1. First `code` item", "First code item")]
    [InlineData("See [Heavy queries](../../a.md) and ![img](x.png)", "See Heavy queries and img")]
    [InlineData("~~old~~ ++new++ __bold__ *it*", "old new bold it")]
    [InlineData("snake_case_name stays", "snake_case_name stays")]
    [InlineData("2 * 3 * 4", "2 * 3 * 4")]
    public void Clean_removes_markdown_syntax(string line, string expected)
    {
        Assert.Equal(expected, MarkdownPlainText.Clean(line));
    }

    [Theory]
    [InlineData("```sql")]
    [InlineData("---")]
    [InlineData("| --- | :---: |")]
    public void Clean_drops_lines_that_hold_only_syntax(string line)
    {
        Assert.Equal(string.Empty, MarkdownPlainText.Clean(line));
    }

    [Fact]
    public void FirstLine_skips_fences_and_empty_lines_and_is_shortened()
    {
        Assert.Equal("SELECT 1", MarkdownPlainText.FirstLine("\n```sql\nSELECT 1\n```"));
        Assert.Equal(5, MarkdownPlainText.FirstLine("## " + new string('a', 50), 5).Length);
        Assert.Equal(string.Empty, MarkdownPlainText.FirstLine("```\n```"));
    }
}
