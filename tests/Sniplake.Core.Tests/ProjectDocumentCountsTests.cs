using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ProjectDocumentCountsTests
{
    private static Document Doc(string folder, DocumentStatus status = DocumentStatus.Draft)
    {
        var document = new Document { Title = "T", FileName = "t.md", FolderPath = folder };
        DocumentStatusField.Set(document, status);

        return document;
    }

    [Fact]
    public void Documents_of_a_project_include_its_root_and_subfolders_only()
    {
        var inRoot = Doc("Alpha");
        var inKind = Doc("Alpha/Plans");
        var deep = Doc("Alpha/Plans/Old");
        var other = Doc("Alphabet");
        var otherProject = Doc("Beta/Plans");

        var result = ProjectDocumentCounts.DocumentsOf([inRoot, inKind, deep, other, otherProject], "Alpha").ToList();

        Assert.Equal([inRoot, inKind, deep], result);
    }

    [Fact]
    public void The_folder_name_is_matched_in_any_letter_case()
    {
        Assert.Single(ProjectDocumentCounts.DocumentsOf([Doc("alpha/plans")], "Alpha"));
    }

    [Fact]
    public void Counts_have_all_five_statuses_in_order_even_when_empty()
    {
        var counts = ProjectDocumentCounts.ByStatus([]);

        Assert.Equal(
            [DocumentStatus.Draft, DocumentStatus.Editing, DocumentStatus.Done, DocumentStatus.Out, DocumentStatus.Obsolete],
            counts.Select(c => c.Status));
        Assert.All(counts, c => Assert.Equal(0, c.Count));
    }

    [Fact]
    public void Counts_add_up_per_status_and_include_closed_documents()
    {
        var documents = new[]
        {
            Doc("A", DocumentStatus.Draft),
            Doc("A", DocumentStatus.Editing),
            Doc("A", DocumentStatus.Editing),
            Doc("A", DocumentStatus.Done),
            Doc("A", DocumentStatus.Out),
            Doc("A", DocumentStatus.Obsolete),
            Doc("A", DocumentStatus.Obsolete),
        };

        var counts = ProjectDocumentCounts.ByStatus(documents).ToDictionary(c => c.Status, c => c.Count);

        Assert.Equal(1, counts[DocumentStatus.Draft]);
        Assert.Equal(2, counts[DocumentStatus.Editing]);
        Assert.Equal(1, counts[DocumentStatus.Done]);
        Assert.Equal(1, counts[DocumentStatus.Out]);
        Assert.Equal(2, counts[DocumentStatus.Obsolete]);
    }

    [Fact]
    public void Documents_are_filtered_by_status()
    {
        var working = Doc("A", DocumentStatus.Editing);
        var draft = Doc("A");
        var done = Doc("A", DocumentStatus.Done);

        Assert.Equal([working], ProjectDocumentCounts.WithStatus([working, draft, done], DocumentStatus.Editing));
        Assert.Equal([draft], ProjectDocumentCounts.WithStatus([working, draft, done], DocumentStatus.Draft));
        Assert.Empty(ProjectDocumentCounts.WithStatus([working, draft, done], DocumentStatus.Obsolete));
    }

    [Fact]
    public void The_listed_statuses_are_all_but_out()
    {
        Assert.Equal(
            Enum.GetValues<DocumentStatus>().Where(s => s != DocumentStatus.Out),
            ProjectDocumentCounts.ListedStatuses);
    }

    private static ProjectInfo Info(params DocumentKind[] enabled) =>
        new("Alpha", Kinds: enabled.ToDictionary(DocumentKinds.Key, _ => new ProjectKindSetting()));

    private static Document KindDoc(string folder, string? kind)
    {
        var document = Doc(folder);
        if (kind is not null)
        {
            document.Fields[DocumentKindField.FieldName] = kind;
        }

        return document;
    }

    [Fact]
    public void Kinds_count_documents_by_their_own_field_and_the_rest_belong_to_no_kind()
    {
        var info = Info(DocumentKind.Note, DocumentKind.Plan, DocumentKind.Analysis);
        var documents = new[]
        {
            KindDoc("Alpha/plans", "plan"), KindDoc("Alpha/Misc", "plan"), KindDoc("Alpha/analysis", "analysis"),
            KindDoc("Alpha", null), KindDoc("Alpha/plans", null),
        };

        var counts = ProjectDocumentCounts.ByKind(documents, "Alpha", info).ToDictionary(c => c.Kind, c => c.Count);

        Assert.Equal(2, counts[DocumentKind.Plan]);
        Assert.Equal(1, counts[DocumentKind.Analysis]);
        Assert.Equal(0, counts[DocumentKind.Note]);
        Assert.Null(DocumentKindField.Get(documents[4])); // a folder called "plans" gives no kind
    }

    [Fact]
    public void Only_enabled_kinds_are_listed_documents_included()
    {
        var kinds = ProjectDocumentCounts.ByKind([], "Alpha", Info(DocumentKind.Decision)).Select(c => c.Kind).ToList();

        Assert.Contains(DocumentKind.Decision, kinds);
        Assert.DoesNotContain(DocumentKind.Note, kinds);
        Assert.DoesNotContain(DocumentKind.Plan, kinds);
    }

    private static Document WithStatus(Document document, DocumentStatus status)
    {
        DocumentStatusField.Set(document, status);
        return document;
    }

    [Fact]
    public void Processes_are_the_kinds_followed_by_the_out_documents()
    {
        var info = Info(DocumentKind.Plan);
        var documents = new[]
        {
            KindDoc("Alpha/plans", "plan"), WithStatus(KindDoc("Alpha/plans", "plan"), DocumentStatus.Out), WithStatus(KindDoc("Alpha/notes", "note"), DocumentStatus.Out), WithStatus(KindDoc("Alpha/notes", "note"), DocumentStatus.Done),
        };
        DocumentStatusField.SetHandOff(documents[1], new HandOff(null, null, true)); // waits for a return: active

        var processes = ProjectDocumentCounts.ByProcess(documents, "Alpha", info);

        Assert.Null(processes[^1].Kind);
        Assert.Equal(1, processes[^1].Count); // the out document without a return is closed
        Assert.Equal(2, processes.Single(p => p.Kind == DocumentKind.Plan).Count); // draft + out waiting for a return
        Assert.Equal(ProjectDocumentCounts.ByKind(documents, "Alpha", info).Select(k => k.Kind), processes.SkipLast(1).Select(p => p.Kind!.Value));
    }

    [Fact]
    public void A_project_without_info_has_no_kinds()
    {
        Assert.Empty(ProjectDocumentCounts.ByKind([Doc("Alpha"), Doc("Alpha/plans")], "Alpha", null));
    }

    [Fact]
    public void A_document_with_an_unknown_status_counts_as_a_draft()
    {
        var document = Doc("A");
        document.Fields[DocumentStatusField.FieldName] = "moved";

        Assert.Equal(1, ProjectDocumentCounts.ByStatus([document]).Single(c => c.Status == DocumentStatus.Draft).Count);
    }
}
