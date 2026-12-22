using Sniplake.Core.Models;

namespace Sniplake.Core.Tests;

public class DocumentTemplateStructureTests
{
    private static DocumentTemplate Template(string body) => new() { FileName = "t.md", Name = "t", Content = body };

    private static bool Structured(string body) => Template(body).IsStructured();

    [Theory]
    [InlineData("{{content}}")]
    [InlineData("\n  {{content}}  \n\n")]
    public void OnlyTheContentPlaceholder_IsSimple(string body) => Assert.False(Structured(body));

    [Theory]
    [InlineData("")]
    [InlineData("# Title\n\n{{content}}")]
    [InlineData("{{content}}\n\nMore text")]
    [InlineData("```sql\n{{content}}\n```")]
    [InlineData("- [ ] {{content}}")]
    [InlineData("{{content}} {{date}}")]
    public void AnythingMore_IsStructured(string body) => Assert.True(Structured(body));

    [Theory]
    [InlineData("```sql\n{{content}}\n```")]
    [InlineData("# {{title}}\n\n```\n{{content}}\n```\n")]
    [InlineData("~~~bash\n{{content}}\n~~~")]
    [InlineData("```\nSELECT 1;\n{{content}}\n```\n\nNotes")]
    public void ContentInsideAFence_IsACodeBlockTemplate(string body) => Assert.True(Template(body).PutsContentInCodeBlock());

    [Theory]
    [InlineData("{{content}}")]
    [InlineData("## Question\n\n{{content}}\n\n## Findings")]
    [InlineData("```sql\nSELECT 1;\n```\n\n{{content}}")]
    [InlineData("Use `{{content}}` here")]
    [InlineData("```sql\nSELECT 1;")]
    public void ContentOutsideAFence_IsNot(string body) => Assert.False(Template(body).PutsContentInCodeBlock());

    [Fact]
    public void ACodeBlockTemplateIsStillStructuredForTheServer() =>
        Assert.True(Structured("```sql\n{{content}}\n```"));
}
