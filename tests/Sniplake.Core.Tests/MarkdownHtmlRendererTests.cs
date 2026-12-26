using Sniplake.Core.Markdown;

namespace Sniplake.Core.Tests;

public class MarkdownHtmlRendererTests
{
    private static string Body(string markdown, MarkdownHtmlRenderer.CodeHighlighter? highlighter = null) =>
        new MarkdownHtmlRenderer(highlighter).RenderBody(markdown);

    [Fact]
    public void RendersCommonMarkdown()
    {
        var html = Body("# Naslov\n\nTekst s **podebljanim** i `kodom`.\n\n- a\n- b\n");

        Assert.Contains("<h1", html);
        Assert.Contains("<strong>podebljanim</strong>", html);
        Assert.Contains("<code>kodom</code>", html);
        Assert.Contains("<li>a</li>", html);
    }

    [Fact]
    public void RendersTablesAndTaskLists()
    {
        var html = Body("| A | B |\n|---|---|\n| 1 | 2 |\n\n- [x] gotovo\n- [ ] otvoreno\n");

        Assert.Contains("<table>", html);
        Assert.Contains("<td>1</td>", html);
        Assert.Contains("checkbox", html);
    }

    [Fact]
    public void ToAiNote_BecomesANoteWithoutTheMarker()
    {
        var html = Body("Prije.\n\n[!TOAI] Odlučeno, **tri** pokušaja.\n\nPoslije.\n");

        Assert.Contains("class=\"note note-toai\"", html);
        Assert.Contains("Odlučeno, <strong>tri</strong> pokušaja.", html);
        Assert.DoesNotContain("TOAI", html);
        Assert.Contains("<p>Prije.</p>", html);
    }

    [Fact]
    public void FromAiNote_IsRecognisedInAnyCase()
    {
        var html = Body("[!fromai] Što misliš o ovome?\n");

        Assert.Contains("class=\"note note-fromai\"", html);
        Assert.Contains("<p class=\"note note-fromai\">Što misliš o ovome?</p>", html);
    }

    [Fact]
    public void Note_MarkerAloneOnItsLine_KeepsTheLinesBelow()
    {
        var html = Body("[!TOAI]\nPrva crta\nDruga crta\n");

        Assert.Contains("class=\"note note-toai\"", html);
        Assert.StartsWith("<p class=\"note note-toai\">Prva crta", html);
        Assert.Contains("Druga crta", html);
    }

    [Fact]
    public void Note_InsideAQuote_MarksTheQuote()
    {
        var html = Body("> [!TOAI] Dopuni analizu.\n> Još jedna crta.\n");

        Assert.Contains("note note-toai", html);
        Assert.DoesNotContain("TOAI", html);
        Assert.Contains("Dopuni analizu.", html);
        Assert.Contains("Još jedna crta.", html);
    }

    [Theory]
    [InlineData("> [!TOAI]\n> Ovo je sada ok", "markdown-alert-toai")]
    [InlineData("> [!FROMAI]\n> Pitanje?", "markdown-alert-fromai")]
    public void Note_MarkerAloneInAQuote_IsStyledThroughTheAlertClass(string markdown, string cssClass)
    {
        var page = new MarkdownHtmlRenderer().RenderPage(markdown);

        Assert.Contains("<div class=\"markdown-alert " + cssClass + "\">", page);
        Assert.Contains("." + cssClass + ":before", page);
        Assert.DoesNotContain("TOAI]", page);
    }

    [Theory]
    [InlineData("Običan tekst s [!TOAI] usred rečenice.")]
    [InlineData("[!TODO] nešto drugo")]
    [InlineData("```\n[!TOAI] u kodu\n```")]
    public void Note_OnlyAtTheStartOfABlock(string markdown)
    {
        Assert.DoesNotContain("class=\"note", Body(markdown));
    }

    [Fact]
    public void Note_StaysInsideTheBlockNumbersOfBlockEditing()
    {
        var html = new MarkdownHtmlRenderer().RenderEditableBody("[!TOAI] Bilješka\n");

        Assert.Contains("note-toai", html);
        Assert.Contains("data-i=\"0\"", html);
    }

    [Fact]
    public void Page_CarriesTheNoteStylesInLightAndDark()
    {
        var renderer = new MarkdownHtmlRenderer();

        Assert.Contains(".note-toai:before", renderer.RenderPage("x"));
        Assert.Contains("#2c2a1c", renderer.RenderPage("x", dark: true));
        Assert.Contains(".note-fromai:before", renderer.RenderExportPage("t", "x"));
    }

    private const string Diagram ="```mermaid\ngraph TD\n  A[\"<b>x</b>\"] --> B\n```\n";

    [Fact]
    public void MermaidBlock_IsWrittenEncodedAndNotHighlighted()
    {
        var highlighted = false;
        var html = Body(Diagram, (_, code) => { highlighted = true; return code; });

        Assert.False(highlighted);
        Assert.Contains("<pre class=\"mermaid\">graph TD", html);
        Assert.Contains("&lt;b&gt;x&lt;/b&gt;", html);
        Assert.DoesNotContain("<b>", html);
    }

    [Fact]
    public void Page_LoadsMermaid_OnlyWhenGivenAnAddressAndTheDocumentHasADiagram()
    {
        var renderer = new MarkdownHtmlRenderer();
        const string url = "https://assets.local/mermaid.min.js";

        var withDiagram = renderer.RenderPage(Diagram, dark: true, mermaidScriptUrl: url);
        Assert.Contains("<script src=\"" + url + "\">", withDiagram);
        Assert.Contains("securityLevel:'strict'", withDiagram);
        Assert.Contains("theme:'dark'", withDiagram);

        Assert.DoesNotContain("mermaid.min.js", renderer.RenderPage(Diagram));
        Assert.DoesNotContain("mermaid.min.js", renderer.RenderPage("# bez dijagrama", mermaidScriptUrl: url));
    }

    [Fact]
    public void Page_TextThatLooksLikeAMermaidBlock_DoesNotLoadMermaid()
    {
        var html = new MarkdownHtmlRenderer().RenderPage("`<pre class=\"mermaid\">` u tekstu", mermaidScriptUrl: "https://a/m.js");

        Assert.DoesNotContain("<script", html);
    }

    [Fact]
    public void RawHtml_IsNotPassedThrough()
    {
        var html = Body("<script>alert(1)</script>\n\nTekst <img src=x onerror=alert(1)> kraj");

        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<img", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Theory]
    [InlineData("[x](javascript:alert(1))")]
    [InlineData("[x](file:///C:/Windows/win.ini)")]
    [InlineData("[x](other.txt)")]
    [InlineData("[x](C:/a/other.md)")]
    [InlineData("![x](file:///C:/secret.png)")]
    [InlineData("<javascript:alert(1)>")]
    public void UnsafeLinksAndImages_AreNeutralized(string markdown)
    {
        var html = Body(markdown);

        Assert.DoesNotContain("javascript:", html);
        Assert.DoesNotContain("file:", html);
        Assert.DoesNotContain("other.txt", html);
        Assert.DoesNotContain("C:/a", html);
    }

    [Theory]
    [InlineData("[x](https://example.com/a)", "https://example.com/a")]
    [InlineData("[x](http://example.com)", "http://example.com")]
    [InlineData("[x](mailto:a@b.hr)", "mailto:a@b.hr")]
    [InlineData("[x](#odjeljak)", "#odjeljak")]
    [InlineData("[x](../../Plans/SQL/heavy-queries.md)", "../../Plans/SQL/heavy-queries.md")]
    public void SafeLinks_AreKept(string markdown, string expectedHref)
    {
        Assert.Contains($"href=\"{expectedHref}\"", Body(markdown));
    }

    [Fact]
    public void CodeBlock_WithoutHighlighter_IsEscapedPlainText()
    {
        var html = Body("```sql\nSELECT * FROM T WHERE a < 1 AND b > 2;\n```");

        Assert.Contains("<pre><code>SELECT * FROM T WHERE a &lt; 1 AND b &gt; 2;", html);
    }

    [Fact]
    public void CodeBlock_UsesHighlighterForItsLanguage()
    {
        string? seenLanguage = null;
        string? seenCode = null;

        var html = Body("```sql\nSELECT 1\n```", (language, code) =>
        {
            seenLanguage = language;
            seenCode = code;
            return "<span class=\"kw\">SELECT</span> 1";
        });

        Assert.Equal("sql", seenLanguage);
        Assert.Equal("SELECT 1", seenCode);
        Assert.Contains("<pre><code><span class=\"kw\">SELECT</span> 1</code></pre>", html);
    }

    [Fact]
    public void CodeBlock_HighlighterReturningNull_FallsBackToPlainText()
    {
        var html = Body("```unknown\na < b\n```", (_, _) => null);

        Assert.Contains("<pre><code>a &lt; b", html);
    }

    [Fact]
    public void CodeBlock_WithoutLanguage_DoesNotCallHighlighter()
    {
        var called = false;

        Body("```\nplain\n```", (_, _) =>
        {
            called = true;
            return null;
        });

        Assert.False(called);
    }

    [Fact]
    public void IndentedCodeBlock_IsRendered()
    {
        Assert.Contains("<pre><code>kod", Body("tekst\n\n    kod\n"));
    }

    [Fact]
    public void Page_WrapsBodyWithStylesAndEncoding()
    {
        var page = new MarkdownHtmlRenderer().RenderPage("# Hej");

        Assert.StartsWith("<!DOCTYPE html>", page);
        Assert.Contains("charset=\"utf-8\"", page);
        Assert.Contains("<style>", page);
        Assert.Contains("<h1", page);
    }

    [Fact]
    public void Page_UsesDarkColorsOnlyWhenAsked()
    {
        var renderer = new MarkdownHtmlRenderer();

        Assert.DoesNotContain("background: #171C28", renderer.RenderPage("x"));
        Assert.Contains("background: #171C28", renderer.RenderPage("x", dark: true)); // the dark blue of the app's panes, as the editor has
    }

    [Fact]
    public void EmptyMarkdown_GivesEmptyBody()
    {
        Assert.Equal(string.Empty, Body("").Trim());
    }

    [Fact]
    public void ExportPage_UsesTheChosenTheme_AndDefaultAddsNothing()
    {
        var renderer = new MarkdownHtmlRenderer();
        var plain = renderer.RenderExportPage("t", "> q");
        var docs = renderer.RenderExportPage("t", "> q", theme: MarkdownTheme.Docs);

        Assert.DoesNotContain("#eef4ff", plain);
        Assert.Contains("#eef4ff", docs);
    }

    [Fact]
    public void Page_AddsDarkColoursOfTheThemeOnlyOnTheDarkPage()
    {
        var renderer = new MarkdownHtmlRenderer();

        Assert.Contains("#1C2740", renderer.RenderPage("> q", dark: true, theme: MarkdownTheme.Docs));
        Assert.DoesNotContain("#1C2740", renderer.RenderPage("> q", dark: false, theme: MarkdownTheme.Docs));
    }
}
