using Sniplake.Core.Models;

namespace Sniplake.Core.Tests;

public class DocumentCodeBlocksTests
{
    [Fact]
    public void NoBlocks_ReturnsEmpty()
    {
        Assert.Empty(DocumentCodeBlocks.Get("just text\nmore text"));
    }

    [Fact]
    public void BlockWithCommentAround_ReturnsOnlyTheCode()
    {
        var blocks = DocumentCodeBlocks.Get("Some comment\n\n```sql\nSELECT 1;\n```\n\nAnother comment");

        var block = Assert.Single(blocks);
        Assert.Equal("sql", block.Language);
        Assert.Equal("SELECT 1;", block.Code);
    }

    [Fact]
    public void Title_IsLastTextLineBeforeBlock_WithoutMarkers()
    {
        var blocks = DocumentCodeBlocks.Get("intro\n## Restart service:\n\n```powershell\nRestart-Service x\n```");

        Assert.Equal("Restart service", Assert.Single(blocks).Title);
    }

    [Fact]
    public void ConsecutiveBlocks_SecondHasNoTitle()
    {
        var blocks = DocumentCodeBlocks.Get("First\n```\na\n```\n```\nb\n```");

        Assert.Equal(2, blocks.Count);
        Assert.Equal("First", blocks[0].Title);
        Assert.Equal(string.Empty, blocks[1].Title);
    }

    [Fact]
    public void FenceInsideOtherFence_IsPartOfTheCode()
    {
        var blocks = DocumentCodeBlocks.Get("~~~md\n```sql\nSELECT 1;\n```\n~~~");

        var block = Assert.Single(blocks);
        Assert.Contains("```sql", block.Code);
    }

    [Fact]
    public void UnclosedBlock_RunsToTheEnd_EmptyBlocksAreSkipped()
    {
        var blocks = DocumentCodeBlocks.Get("```\n```\n```bash\nls\npwd");

        var block = Assert.Single(blocks);
        Assert.Equal("ls\npwd", block.Code);
    }

    [Fact]
    public void CrLfLineEndings_AreHandled()
    {
        var blocks = DocumentCodeBlocks.Get("t\r\n```\r\na\r\nb\r\n```\r\n");

        Assert.Equal("a\nb", Assert.Single(blocks).Code);
    }
}
