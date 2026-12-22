using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

public class LinkSpaceEncodingTests
{
    [Theory]
    [InlineData("See [plan](Plans/Export podataka/plan x.md).", "See [plan](Plans/Export%20podataka/plan%20x.md).")]
    [InlineData("[a](../b c/d.md#top)", "[a](../b%20c/d.md#top)")]
    [InlineData("[ok](plain/a.md)", "[ok](plain/a.md)")]
    [InlineData("[web](https://x.com/a b.md)", "[web](https://x.com/a b.md)")]
    [InlineData("[t](<A b/c.md>)", "[t](<A b/c.md>)")]
    [InlineData("[x](not a note)", "[x](not a note)")]
    public void EncodesSpacesOnlyInDocumentLinks(string input, string expected) =>
        Assert.Equal(expected, DocumentInput.EncodeLinkSpaces(input));

    [Fact]
    public void LeavesCodeBlocksAlone()
    {
        var text = "```\n[a](x y/z.md)\n```\n[b](x y/z.md)";
        Assert.Equal("```\n[a](x y/z.md)\n```\n[b](x%20y/z.md)", DocumentInput.EncodeLinkSpaces(text));
    }
}
