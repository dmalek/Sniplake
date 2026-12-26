using System.Text;
using Sniplake.Core.Import;

namespace Sniplake.Core.Tests;

public class HtmlImportConverterTests
{
    private static string Md(string html) => HtmlImportConverter.ConvertHtml(html).Markdown.TrimEnd('\n');

    [Fact]
    public void Handles_html_and_htm()
    {
        var converter = new HtmlImportConverter();
        Assert.True(converter.CanHandle(".HTML"));
        Assert.True(converter.CanHandle(".htm"));
        Assert.False(converter.CanHandle(".md"));
    }

    [Fact]
    public void Headings_paragraphs_and_emphasis()
    {
        var md = Md("<h1>Title</h1><p>One <strong>bold</strong> and <em>italic</em> and <del>gone</del>.</p><h3>Sub</h3><p>Two</p>");
        Assert.Equal("# Title\n\nOne **bold** and *italic* and ~~gone~~.\n\n### Sub\n\nTwo", md);
    }

    [Fact]
    public void Emphasis_keeps_the_spaces_outside_the_markers()
    {
        Assert.Equal("a **b** c", Md("<p>a<strong> b </strong>c</p>"));
    }

    [Fact]
    public void Lists_nested_ordered_and_tasks()
    {
        var md = Md("<ul><li>A<ul><li>A1</li></ul></li><li>B</li></ul><ol start=\"3\"><li>x</li><li>y</li></ol>"
            + "<ul><li><input type=\"checkbox\" checked> done</li><li><input type=\"checkbox\"> todo</li></ul>");
        Assert.Equal("- A\n  - A1\n- B\n\n3. x\n4. y\n\n- [x] done\n- [ ] todo", md);
    }

    [Fact]
    public void Links_and_images_with_safe_addresses_only()
    {
        var md = Md("<p><a href=\"https://x.org/a b\">site</a> <a href=\"javascript:alert(1)\">bad</a> <img src=\"https://x.org/i.png\" alt=\"pic\"> <img src=\"data:image/png;base64,AAAA\" alt=\"inline\"></p>");
        Assert.Equal("[site](<https://x.org/a b>) bad ![pic](https://x.org/i.png) inline", md);
        Assert.DoesNotContain("javascript", md);
    }

    [Fact]
    public void Code_blocks_with_language_and_inline_code()
    {
        var md = Md("<p>Use <code>a`b</code>.</p><pre><code class=\"language-csharp\">var x = 1;\nvar y = \"```\";\n</code></pre>");
        Assert.Equal("Use ``a`b``.\n\n````csharp\nvar x = 1;\nvar y = \"```\";\n````", md);
    }

    [Fact]
    public void Quote_rule_and_table()
    {
        var md = Md("<blockquote><p>q1</p><p>q2</p></blockquote><hr><table><tr><th>A</th><th>B</th></tr><tr><td>1|2</td><td>x</td></tr></table>");
        Assert.Equal("> q1\n>\n> q2\n\n---\n\n| A | B |\n| --- | --- |\n| 1\\|2 | x |", md);
    }

    [Fact]
    public void Scripts_styles_and_embedded_content_are_dropped_with_a_warning()
    {
        var result = HtmlImportConverter.ConvertHtml("<html><head><title>t</title><style>p{}</style></head><body><script>alert(1)</script><p>text</p><iframe src=\"https://x\"></iframe></body></html>");
        Assert.Equal("text\n", result.Markdown);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public void Characters_that_would_become_formatting_are_escaped()
    {
        Assert.Equal("1\\. not a list *\\*stars\\** snake_case", Md("<p>1. not a list <em>*stars*</em> snake_case</p>"));
    }

    [Fact]
    public void Clipboard_header_is_dropped_and_only_the_fragment_is_converted()
    {
        var clipboard = "Version:0.9\r\nStartHTML:0000000105\r\n<html><body><!--StartFragment--><p>copied</p><!--EndFragment--></body></html>";
        Assert.Equal("copied", Md(clipboard));
    }

    [Fact]
    public void Convert_reads_a_stream_and_rejects_binary()
    {
        var converter = new HtmlImportConverter();
        Assert.Equal("# Hi\n", converter.Convert(new MemoryStream(Encoding.UTF8.GetBytes("<h1>Hi</h1>"))).Markdown);
        var ex = Assert.Throws<ImportException>(() => converter.Convert(new MemoryStream([0x3c, 0x70, 0x3e, 0, 0, 1])));
        Assert.Equal(ImportFailure.InvalidDocument, ex.Failure);
    }

    [Fact]
    public void Empty_page_gives_empty_markdown()
    {
        Assert.Equal("", HtmlImportConverter.ConvertHtml("<html><body></body></html>").Markdown);
    }

    [Fact]
    public void Html_from_a_code_editor_has_no_structure_but_a_page_has()
    {
        Assert.False(HtmlImportConverter.HasStructure("<div style=\"white-space:pre\"><div><span style=\"color:red\">var</span> x;</div></div>"));
        Assert.True(HtmlImportConverter.HasStructure("<!--StartFragment--><h2>Title</h2><!--EndFragment-->"));
        Assert.True(HtmlImportConverter.HasStructure("<p>a <b>b</b></p>"));
    }
}
