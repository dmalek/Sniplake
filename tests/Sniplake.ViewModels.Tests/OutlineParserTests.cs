using Sniplake.ViewModels.SidePanel;

namespace Sniplake.ViewModels.Tests;

public class OutlineParserTests
{
    [Fact]
    public void Finds_headings_with_level_text_and_line()
    {
        var items = OutlineParser.Parse("# One\r\ntext\r\n## Two ##\r\n###### Six");

        Assert.Equal([(1, "One", 1), (2, "Two", 3), (6, "Six", 4)], items.Select(item => (item.Level, item.Text, item.Line)));
    }

    [Fact]
    public void Ignores_headings_inside_code_fences_and_things_that_are_not_headings()
    {
        var text = "```\n# not a heading\n```\n#nospace\n####### seven\n#\n~~~\n# also not\n~~~\n# Real";

        var items = OutlineParser.Parse(text);

        Assert.Equal(["Real"], items.Select(item => item.Text));
        Assert.Equal(10, items[0].Line);
    }

    [Fact]
    public void Text_without_headings_gives_nothing()
    {
        Assert.Empty(OutlineParser.Parse("just text\nmore"));
        Assert.Empty(OutlineParser.Parse(string.Empty));
    }

    [Fact]
    public void Deeper_headings_are_indented()
    {
        var items = OutlineParser.Parse("# A\n### C");

        Assert.Equal(0, items[0].Indent);
        Assert.True(items[1].Indent > items[0].Indent);
    }

    [Fact]
    public void The_indent_follows_the_depth_below_the_highest_level_used()
    {
        var items = OutlineParser.Parse("## A\n### B\n#### C\n## D");

        Assert.Equal([0, 1, 2, 0], items.Select(item => item.Depth));
        Assert.True(items[2].Indent > items[1].Indent);
        Assert.Equal(items[0].Indent, items[3].Indent);
    }
}
