using Sniplake.Core.Markdown.Editing;
using Sniplake.Core.Models;

namespace Sniplake.Core.Tests;

public class DocumentLinkResolverTests
{
    [Fact]
    public void Relative_link_reaches_another_documents_folder()
    {
        var r = DocumentLinkResolver.Resolve("Docs/Guides/setup.md", "../../Plans/SQL/heavy-queries.md");
        Assert.Equal(new ResolvedDocumentLink("Plans/SQL/heavy-queries.md"), r);
    }

    [Fact]
    public void Link_from_the_documents_root_works_without_dots()
    {
        Assert.Equal(new ResolvedDocumentLink("a/b.md"), DocumentLinkResolver.Resolve("x.md", "a/b.md"));
    }

    [Fact]
    public void Link_may_be_written_relative_to_the_project_or_area_root()
    {
        var candidates = DocumentLinkResolver.Candidates("CRM/Analysis/a.md", "Plans/p.md");
        Assert.Equal(
            [
                new ResolvedDocumentLink("CRM/Analysis/Plans/p.md"),
                new ResolvedDocumentLink("CRM/Plans/p.md"),
                new ResolvedDocumentLink("Plans/p.md"),
            ],
            candidates);
    }

    [Fact]
    public void Escaped_characters_fragment_and_query_are_handled()
    {
        var r = DocumentLinkResolver.Resolve("a.md", "My%20Folder/heavy%20queries.md#top");
        Assert.Equal(new ResolvedDocumentLink("My Folder/heavy queries.md"), r);
    }

    [Theory]
    [InlineData("https://example.com/a.md")]
    [InlineData("mailto:a@b.c")]
    [InlineData("#section")]
    [InlineData("C:/x/a.md")]
    [InlineData("/a.md")]
    [InlineData("image.png")]
    [InlineData("../../../../outside.md")]
    public void Other_links_are_not_document_links(string href)
    {
        Assert.Null(DocumentLinkResolver.Resolve("Docs/Guides/setup.md", href));
    }
}
