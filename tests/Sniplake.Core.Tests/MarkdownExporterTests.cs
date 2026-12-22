using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public sealed class MarkdownExporterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sniplake-export").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public async Task Writes_text_named_after_title_and_never_overwrites()
    {
        var first = await MarkdownExporter.ExportAsync("Moj plan", "# A", _folder);
        var second = await MarkdownExporter.ExportAsync("Moj plan", "# B", _folder);

        Assert.Equal("moj-plan.md", Path.GetFileName(first));
        Assert.Equal("moj-plan-2.md", Path.GetFileName(second));
        Assert.Equal("# A", await File.ReadAllTextAsync(first));
    }

    [Fact]
    public async Task Missing_folder_throws()
    {
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => MarkdownExporter.ExportAsync("x", "y", Path.Combine(_folder, "nope")));
    }

    [Theory]
    [InlineData(ExportFormat.Html, "moj-plan.html")]
    [InlineData(ExportFormat.Pdf, "moj-plan.pdf")]
    public void Free_path_uses_extension_of_format(ExportFormat format, string expected)
    {
        Assert.Equal(expected, Path.GetFileName(MarkdownExporter.FreePath("Moj plan", new ExportTarget(format, _folder))));
    }

    [Fact]
    public void Export_page_embeds_title_and_mermaid_script_only_for_diagrams()
    {
        var renderer = new Sniplake.Core.Markdown.MarkdownHtmlRenderer();
        var plain = renderer.RenderExportPage("A <b>", "# Hi", "var x=1;");
        var diagram = renderer.RenderExportPage("A", "```mermaid\ngraph TD; A-->B\n```", "var x='</script>';");

        Assert.Contains("<title>A &lt;b&gt;</title>", plain);
        Assert.DoesNotContain("var x=1;", plain);
        Assert.Contains("var x='<\\/script>';", diagram);
        Assert.Contains("mermaid.initialize", diagram);
    }
}
