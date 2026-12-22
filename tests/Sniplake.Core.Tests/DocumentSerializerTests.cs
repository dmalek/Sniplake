using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentSerializerTests
{
    private readonly DocumentSerializer _serializer = new();

    private const string PlanExample =
        "---\n" +
        "_title: Pronađi duplikate u tablici\n" +
        "_tags: [duplikati, group by]\n" +
        "_created: 2026-11-06T10:15:00\n" +
        "_updated: 2026-11-06T11:00:00\n" +
        "baza: CRM\n" +
        "projekt: Alpha\n" +
        "---\n" +
        "\n" +
        "```sql\nSELECT 1;\n```\n";

    [Fact]
    public void Parse_ReadsSystemAndCustomFieldsAndContent()
    {
        var document = _serializer.Parse(PlanExample, "file-name");

        Assert.Equal("Pronađi duplikate u tablici", document.Title);
        Assert.Equal(new[] { "duplikati", "group by" }, document.Tags);
        Assert.Equal(new DateTime(2026, 11, 6, 10, 15, 0), document.Created);
        Assert.Equal(new DateTime(2026, 11, 6, 11, 0, 0), document.Updated);
        Assert.Equal(new[] { "baza", "projekt" }, document.Fields.Keys);
        Assert.Equal("CRM", document.Fields["baza"]);
        Assert.Equal("```sql\nSELECT 1;\n```\n", document.Content);
    }

    [Fact]
    public void Flagged_IsReadWrittenAndNotKeptAsField()
    {
        var document = _serializer.Parse("---\n_title: A\n_flagged: true\nbaza: CRM\n---\nx", "a");

        Assert.True(document.Flagged);
        Assert.DoesNotContain("_flagged", document.Fields.Keys);

        var text = _serializer.Serialize(document);
        Assert.Contains("_flagged: true", text);
        Assert.True(_serializer.Parse(text, "a").Flagged);
    }

    [Fact]
    public void Flagged_IsOmittedWhenFalse()
    {
        var document = _serializer.Parse(PlanExample, "a");

        Assert.False(document.Flagged);
        Assert.DoesNotContain("_flagged", _serializer.Serialize(document));
    }

    [Fact]
    public void Parse_WithoutHeader_UsesFileNameAsTitleAndWholeTextAsContent()
    {
        var document = _serializer.Parse("# Just text\n", "moja-bilješka");

        Assert.Equal("moja-bilješka", document.Title);
        Assert.Equal("# Just text\n", document.Content);
        Assert.Empty(document.Tags);
    }

    [Fact]
    public void Parse_OpeningDelimiterWithoutClosing_IsTreatedAsContent()
    {
        var document = _serializer.Parse("---\nnot a header\n", "x");

        Assert.Equal("---\nnot a header\n", document.Content);
    }

    [Fact]
    public void Parse_MissingTitle_FallsBackToFileName()
    {
        var document = _serializer.Parse("---\n_tags: [a]\n---\nbody", "fallback");

        Assert.Equal("fallback", document.Title);
        Assert.Equal("body", document.Content);
    }

    [Fact]
    public void Parse_AcceptsCrlfLineEndings()
    {
        var document = _serializer.Parse("---\r\n_title: T\r\nprojekt: P\r\n---\r\n\r\nline 1\r\nline 2", "x");

        Assert.Equal("T", document.Title);
        Assert.Equal("P", document.Fields["projekt"]);
        Assert.Equal("line 1\r\nline 2", document.Content);
    }

    [Fact]
    public void Parse_InvalidYaml_ThrowsDocumentFormatException()
    {
        Assert.Throws<DocumentFormatException>(() => _serializer.Parse("---\n_title: [unclosed\n---\nbody", "x"));
    }

    [Fact]
    public void Serialize_WritesSystemFieldsFirstAndTagsInline()
    {
        var document = _serializer.Parse(PlanExample, "x");

        var text = _serializer.Serialize(document);

        Assert.StartsWith(
            "---\n_title: Pronađi duplikate u tablici\n_tags: [duplikati, group by]\n" +
            "_created: 2026-11-06T10:15:00\n_updated: 2026-11-06T11:00:00\nbaza: CRM\nprojekt: Alpha\n---\n\n",
            text);
    }

    [Fact]
    public void RoundTrip_PreservesUnknownFieldsOfAnyShape()
    {
        const string source =
            "---\n" +
            "_title: T\n" +
            "_tags: []\n" +
            "server: sql-prod-01\n" +
            "ports: [1433, 1434]\n" +
            "owner:\n" +
            "  name: Ana\n" +
            "  team: DBA\n" +
            "empty: \"\"\n" +
            "---\n\nbody";

        var first = _serializer.Parse(source, "x");
        var second = _serializer.Parse(_serializer.Serialize(first), "x");

        Assert.Equal(new[] { "server", "ports", "owner", "empty" }, second.Fields.Keys);
        Assert.Equal("sql-prod-01", second.Fields["server"]);
        Assert.Equal(new object?[] { "1433", "1434" }, ((IEnumerable<object?>)second.Fields["ports"]!).ToArray());
        var owner = (IDictionary<object, object>)second.Fields["owner"]!;
        Assert.Equal("Ana", owner["name"]);
        Assert.Equal("", second.Fields["empty"]);
        Assert.Equal("body", second.Content);
    }

    [Fact]
    public void RoundTrip_KeepsTitlesWithSpecialCharactersAndContentExactly()
    {
        var document = new Document
        {
            Title = "Naslov: s \"navodnicima\" # i dvotočkom",
            Tags = { "c#", "sql server" },
            Content = "\n  leading blank line and indentation\r\nCRLF line\n",
        };
        document.Fields["projekt"] = "Alpha: beta";

        var parsed = _serializer.Parse(_serializer.Serialize(document), "x");

        Assert.Equal(document.Title, parsed.Title);
        Assert.Equal(document.Tags, parsed.Tags);
        Assert.Equal("Alpha: beta", parsed.Fields["projekt"]);
        Assert.Equal(document.Content, parsed.Content);
    }
}
