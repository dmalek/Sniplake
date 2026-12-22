using Sniplake.Core.Models;

namespace Sniplake.Core.Tests;

public class DocumentCopyTextTests
{
    private static string Copy(string content) => DocumentCopyText.Get(new Document { Content = content });

    [Fact]
    public void SingleCodeBlock_CopiesOnlyTheCode()
    {
        Assert.Equal("SELECT 1\nFROM T;", Copy("```sql\nSELECT 1\nFROM T;\n```\n"));
    }

    [Fact]
    public void SingleCodeBlock_WithSurroundingBlankLinesAndCrlf()
    {
        Assert.Equal("a\nb", Copy("\r\n```cs\r\na\r\nb\r\n```\r\n\r\n"));
    }

    [Fact]
    public void SingleCodeBlock_KeepsIndentationAndInnerBlankLines()
    {
        Assert.Equal("  indented\n\nlast", Copy("```\n  indented\n\nlast\n```"));
    }

    [Fact]
    public void EmptyCodeBlock_GivesEmptyText()
    {
        Assert.Equal("", Copy("```sql\n```"));
    }

    [Fact]
    public void TextAroundTheBlock_CopiesEverything()
    {
        const string content = "Opis upita:\n\n```sql\nSELECT 1;\n```";

        Assert.Equal(content, Copy(content));
    }

    [Fact]
    public void TwoCodeBlocks_CopiesEverything()
    {
        const string content = "```sql\nSELECT 1;\n```\n\n```cs\nvar x = 1;\n```";

        Assert.Equal(content, Copy(content));
    }

    [Fact]
    public void PlainText_IsTrimmedAtTheEdgesOnly()
    {
        Assert.Equal("  line 1\nline 2", Copy("\n\n  line 1\nline 2  \n\n"));
    }

    [Fact]
    public void UnclosedBlock_IsPlainText()
    {
        Assert.Equal("```sql\nSELECT 1;", Copy("```sql\nSELECT 1;"));
    }
}
