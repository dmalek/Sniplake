using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ProjectBoardTests
{
    private static Document Doc(string folder, string title, DocumentStatus status, string? outFor = null, DateTime? updated = null, bool expectReturn = true)
    {
        var document = new Document { Title = title, FileName = title + ".md", FolderPath = folder, Updated = updated };
        DocumentStatusField.Set(document, status, status == DocumentStatus.Out ? new HandOff(outFor, null, expectReturn) : null);
        // The tests name the kind by the folder for brevity; the kind itself is stored in the document.
        var kindFolder = folder.Split('/').Skip(1).FirstOrDefault()?.ToLowerInvariant();
        if (kindFolder == "plans") { DocumentKindField.Set(document, DocumentKind.Plan); }
        else if (kindFolder == "analysis") { DocumentKindField.Set(document, DocumentKind.Analysis); }
        else if (kindFolder == "notes") { DocumentKindField.Set(document, DocumentKind.Note); }

        return document;
    }

    private static ProjectInfo Info(params DocumentKind[] enabled) =>
        new("Alpha", Kinds: enabled.ToDictionary(DocumentKinds.Key, _ => new ProjectKindSetting()));

    [Fact]
    public void All_documents_are_listed_in_a_column_per_status_whatever_their_kind_and_the_closed_ones_are_left_out()
    {
        var plan = Doc("Alpha/plans", "P", DocumentStatus.Editing);
        var loose = Doc("Alpha/misc", "L", DocumentStatus.Editing);
        var done = Doc("Alpha/notes", "D", DocumentStatus.Done);
        var obsolete = Doc("Alpha/notes", "O", DocumentStatus.Obsolete);

        var columns = ProjectBoard.ForAll([plan, loose, done, obsolete], Info(DocumentKind.Plan, DocumentKind.Note));

        Assert.Equal(new[] { "L", "P" }, columns.Single(c => c.Status == DocumentStatus.Editing).Documents.Select(n => n.Title));
        Assert.Equal(new[] { "D" }, columns.Single(c => c.Status == DocumentStatus.Done).Documents.Select(n => n.Title));
        Assert.DoesNotContain(columns.SelectMany(c => c.Documents), n => n == obsolete);
    }

    [Fact]
    public void Closed_documents_are_shown_in_an_obsolete_column_after_the_others_when_asked_for()
    {
        var current = Doc("Alpha/plans", "P1", DocumentStatus.Editing);
        var obsolete = Doc("Alpha/plans", "P2", DocumentStatus.Obsolete);

        var forKind = ProjectBoard.ForKind([current, obsolete], "Alpha", Info(DocumentKind.Plan), DocumentKind.Plan, includeClosed: true);
        var forAll = ProjectBoard.ForAll([current, obsolete], Info(DocumentKind.Plan), includeClosed: true);

        Assert.Equal(DocumentStatus.Obsolete, forKind[^1].Status);
        Assert.Equal([obsolete], forKind[^1].Documents);
        Assert.Equal([obsolete], forAll.Single(c => c.Status == DocumentStatus.Obsolete).Documents);
        Assert.DoesNotContain(ProjectBoard.ForAll([current, obsolete], Info(DocumentKind.Plan)), c => c.Status == DocumentStatus.Obsolete);
    }

    [Fact]
    public void A_kind_has_a_column_for_draft_editing_done_and_out_even_when_empty()
    {
        var columns = ProjectBoard.ForKind([], "Alpha", Info(DocumentKind.Plan), DocumentKind.Plan);

        Assert.Equal([DocumentStatus.Draft, DocumentStatus.Editing, DocumentStatus.Done, DocumentStatus.Out], columns.Select(c => c.Status!.Value));
        Assert.All(columns, c => Assert.Empty(c.Documents));
    }

    [Fact]
    public void Only_documents_of_the_kind_are_in_its_columns_and_obsolete_and_closed_out_are_not()
    {
        var plan = Doc("Alpha/plans/Sprint", "P1", DocumentStatus.Editing);
        var analysis = Doc("Alpha/analysis", "A1", DocumentStatus.Editing);
        var obsolete = Doc("Alpha/plans", "P2", DocumentStatus.Obsolete);
        var handedOff = Doc("Alpha/plans", "P3", DocumentStatus.Out, expectReturn: false);
        var waiting = Doc("Alpha/plans", "P4", DocumentStatus.Out, "Review");

        var columns = ProjectBoard.ForKind([plan, analysis, obsolete, handedOff, waiting], "Alpha",
            Info(DocumentKind.Plan, DocumentKind.Analysis), DocumentKind.Plan);

        Assert.Equal([plan], columns.Single(c => c.Status == DocumentStatus.Editing).Documents);
        Assert.Equal([waiting], columns.Single(c => c.Status == DocumentStatus.Out).Documents);
        Assert.Equal(2, columns.Sum(c => c.Documents.Count));
    }

    [Fact]
    public void Documents_in_a_column_are_in_the_order_of_the_list()
    {
        var ten = Doc("Alpha/plans", "Plan 10", DocumentStatus.Draft);
        var two = Doc("Alpha/plans", "Plan 2", DocumentStatus.Draft);

        var column = ProjectBoard.ForKind([ten, two], "Alpha", Info(DocumentKind.Plan), DocumentKind.Plan)[0];

        Assert.Equal([two, ten], column.Documents);
    }

    [Fact]
    public void Out_documents_are_grouped_by_purpose_with_the_ones_without_one_last()
    {
        var none = Doc("Alpha/plans", "N", DocumentStatus.Out);
        var review = Doc("Alpha/plans", "R", DocumentStatus.Out, "Review");
        var review2 = Doc("Alpha/notes", "R2", DocumentStatus.Out, "review");
        var dev = Doc("Alpha/plans", "D", DocumentStatus.Out, "Development");
        var working = Doc("Alpha/plans", "W", DocumentStatus.Editing);

        var columns = ProjectBoard.ForOut([none, review, review2, dev, working]);

        Assert.Equal(["Development", "Review", ""], columns.Select(c => c.Purpose));
        Assert.Equal(2, columns[1].Documents.Count);
        Assert.All(columns, c => Assert.Null(c.Status));
    }

    [Fact]
    public void Out_documents_without_a_return_are_closed_and_not_on_the_board() =>
        Assert.Empty(ProjectBoard.ForOut([Doc("Alpha/plans", "C", DocumentStatus.Out, "Review", expectReturn: false)]));

    [Fact]
    public void Nothing_out_means_no_columns() =>
        Assert.Empty(ProjectBoard.ForOut([Doc("Alpha/plans", "W", DocumentStatus.Editing)]));
}
