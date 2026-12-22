using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentKindTests
{
    private static ProjectInfo Info(params DocumentKind[] enabled) =>
        new("Alpha", Kinds: enabled.ToDictionary(DocumentKinds.Key, _ => new ProjectKindSetting()));

    private static Document Doc(string folder, string? kindField = null)
    {
        var document = new Document { Title = "T", FileName = "t.md", FolderPath = folder };
        if (kindField is not null)
        {
            document.Fields[DocumentKindField.FieldName] = kindField;
        }

        return document;
    }

    [Fact]
    public void The_kind_is_the_own_field_wherever_the_document_lies()
    {
        Assert.Equal(DocumentKind.Analysis, DocumentKindField.Get(Doc("Alpha/plans", "analysis")));
        Assert.Equal(DocumentKind.Plan, DocumentKindField.Get(Doc("Alpha", "plan")));
    }

    [Fact]
    public void A_document_without_the_field_has_no_kind_whatever_its_folder_is_called()
    {
        Assert.Null(DocumentKindField.Get(Doc("Alpha/plans/Old")));
        Assert.Null(DocumentKindField.Get(Doc("Alpha/Misc")));
        Assert.Null(DocumentKindField.Get(Doc("Alpha")));
    }

    [Theory]
    [InlineData("Analysis", DocumentKind.Analysis)]
    [InlineData("  plan ", DocumentKind.Plan)]
    public void The_key_is_read_in_any_letter_case(string value, DocumentKind expected)
    {
        Assert.Equal(expected, DocumentKindField.Get(Doc("Alpha/Misc", value)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("3")]
    public void A_value_that_is_not_a_kind_means_no_kind(string value)
    {
        Assert.Null(DocumentKindField.Get(Doc("Alpha/plans", value)));
    }

    [Fact]
    public void A_kind_the_project_has_turned_off_is_kept()
    {
        Assert.Equal(DocumentKind.Risk, DocumentKindField.Get(Doc("Alpha/Misc", "risk")));
    }

    [Fact]
    public void Set_writes_the_key_after_the_id_and_status_fields()
    {
        var document = Doc("Alpha/Misc");
        document.Fields["_id"] = "x";
        document.Fields["_status"] = "editing";
        document.Fields["owner"] = "me";

        DocumentKindField.Set(document, DocumentKind.Decision);

        Assert.Equal(["_id", "_status", "_kind", "owner"], document.Fields.Keys);
        Assert.Equal("decision", document.Fields["_kind"]);
    }

    [Fact]
    public void Clear_removes_the_field()
    {
        var document = Doc("Alpha/Misc", "plan");

        DocumentKindField.Clear(document);

        Assert.Null(DocumentKindField.Get(document));
    }

    [Fact]
    public void Counts_and_the_board_follow_the_own_field()
    {
        var info = Info(DocumentKind.Plan, DocumentKind.Analysis);
        var documents = new[] { Doc("Alpha/plans"), Doc("Alpha/Misc", "analysis"), Doc("Alpha/plans", "analysis") };

        var counts = ProjectDocumentCounts.ByKind(documents, "Alpha", info).ToDictionary(c => c.Kind, c => c.Count);

        Assert.Equal(0, counts[DocumentKind.Plan]);
        Assert.Equal(2, counts[DocumentKind.Analysis]);
    }
}
