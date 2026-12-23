using Sniplake.Core.Markdown;

namespace Sniplake.Core.Tests;

public class BlockEditShapesTests
{
    [Theory]
    [InlineData("# Title", BlockEditShape.SingleLine)]
    [InlineData("### ", BlockEditShape.SingleLine)]
    [InlineData("---", BlockEditShape.SingleLine)]
    [InlineData("- item", BlockEditShape.ListItem)]
    [InlineData("- [ ] task", BlockEditShape.ListItem)]
    [InlineData("1. first", BlockEditShape.ListItem)]
    [InlineData("| a | b |\n| --- | --- |\n| 1 | 2 |", BlockEditShape.Table)]
    [InlineData("Some text\nmore", BlockEditShape.Text)]
    [InlineData("```\ncode\n```", BlockEditShape.Text)]
    [InlineData("> quote", BlockEditShape.Text)]
    public void Of_picks_the_shape(string text, BlockEditShape expected) =>
        Assert.Equal(expected, BlockEditShapes.Of(text));

    [Theory]
    [InlineData("- a", "- ")]
    [InlineData("  * a", "  * ")]
    [InlineData("- [x] done", "- [ ] ")]
    [InlineData("- [ ] todo", "- [ ] ")]
    [InlineData("3. c", "4. ")]
    [InlineData("2) b", "3) ")]
    [InlineData("- ", "")]
    [InlineData("- [ ] ", "")]
    [InlineData("text", null)]
    public void NextItemPrefix_continues_the_list(string line, string? expected) =>
        Assert.Equal(expected, BlockEditShapes.NextItemPrefix(line));

    [Theory]
    [InlineData("| a | b |", "|  |  |")]
    [InlineData("| a | b | c", "|  |  |  |")]
    [InlineData("| --- | --- |", "|  |  |")]
    [InlineData("|a\\|b|", "|  |")]
    [InlineData("text", null)]
    public void NextTableRow_has_the_same_number_of_cells(string line, string? expected) =>
        Assert.Equal(expected, BlockEditShapes.NextTableRow(line));
}
