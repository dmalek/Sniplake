using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

[Collection(LocalizationCollection.Name)]
public class DocumentStatusTests
{
    private sealed class FakeRepository : IDocumentRepository
    {
        public Task<DocumentLoadResult> LoadAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new DocumentLoadResult([], []));

        public Task<Document?> LoadAsync(string relativePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<Document?>(null);

        public Task SaveAsync(Document document, bool overwriteExternalChanges = false, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task DeleteAsync(Document document, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MoveAsync(Document document, string newFolderPath, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RenameAsync(Document document, string newTitle, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private static Document Project(string title = "T") => new() { Title = title, FileName = title + ".md" };

    // ---- Model -------------------------------------------------------------------------------------------------

    [Fact]
    public void A_document_without_the_field_is_a_draft()
    {
        Assert.Equal(DocumentStatus.Draft, DocumentStatusField.Get(Project()));
    }

    [Theory]
    [InlineData("editing", DocumentStatus.Editing)]
    [InlineData("Done", DocumentStatus.Done)]
    [InlineData(" OUT ", DocumentStatus.Out)]
    [InlineData("draft", DocumentStatus.Draft)]
    [InlineData("obsolete", DocumentStatus.Obsolete)]
    public void A_valid_value_is_read_ignoring_case(string value, DocumentStatus expected)
    {
        var document = Project();
        document.Fields["_status"] = value;

        Assert.Equal(expected, DocumentStatusField.Get(document));
    }

    [Theory]
    [InlineData("")]
    [InlineData("finished")]
    [InlineData("2")]
    public void An_unknown_value_reads_as_a_draft_and_is_kept(string value)
    {
        var document = Project();
        document.Fields["_status"] = value;

        Assert.Equal(DocumentStatus.Draft, DocumentStatusField.Get(document));
        Assert.Equal(value, document.Fields["_status"]);
    }

    [Fact]
    public void Set_writes_the_english_key_after_the_id()
    {
        var document = Project();
        document.Fields["host"] = "x";
        DocumentId.Ensure(document);

        DocumentStatusField.Set(document, DocumentStatus.Editing);

        Assert.Equal(["_id", "_status", "host"], document.Fields.Keys);
        Assert.Equal("editing", document.Fields["_status"]);
    }

    [Fact]
    public void Set_draft_removes_the_fields()
    {
        var document = Project();
        DocumentStatusField.Set(document, DocumentStatus.Out, new HandOff("Review", "repo", true));

        DocumentStatusField.Set(document, DocumentStatus.Draft);

        Assert.Empty(document.Fields);
    }

    [Fact]
    public void The_hand_off_is_kept_only_for_an_out_document()
    {
        var document = Project();

        DocumentStatusField.Set(document, DocumentStatus.Out, new HandOff(" Review ", "  VS Code: docs/plan.md ", true));
        Assert.Equal(new HandOff("Review", "VS Code: docs/plan.md", true), DocumentStatusField.GetHandOff(document));
        Assert.Equal(["_status", "_outFor", "_outTo", "_outReturn"], document.Fields.Keys);

        DocumentStatusField.Set(document, DocumentStatus.Done, new HandOff("ignored", "ignored", true));
        Assert.Null(DocumentStatusField.GetHandOff(document));
        Assert.Equal(["_status"], document.Fields.Keys);
    }

    [Fact]
    public void Out_without_a_hand_off_has_no_fields_and_does_not_come_back()
    {
        var document = Project();

        DocumentStatusField.Set(document, DocumentStatus.Out);

        Assert.Equal(["_status"], document.Fields.Keys);
        Assert.Equal(new HandOff(null, null, false), DocumentStatusField.GetHandOff(document));
        Assert.True(DocumentStatusField.IsClosed(document));
    }

    [Fact]
    public void Setting_out_again_keeps_the_hand_off_and_setting_it_from_another_status_does_not_inherit_one()
    {
        var document = Project();
        DocumentStatusField.Set(document, DocumentStatus.Out, new HandOff("Review", "Marko", true));

        DocumentStatusField.Set(document, DocumentStatus.Out);
        Assert.Equal(new HandOff("Review", "Marko", true), DocumentStatusField.GetHandOff(document));

        document.Fields["_status"] = "done";
        document.Fields["_outTo"] = "stale";
        DocumentStatusField.Set(document, DocumentStatus.Out);
        Assert.False(document.Fields.ContainsKey("_outTo"));
    }

    [Fact]
    public void Only_true_means_the_document_comes_back()
    {
        var document = Project();
        DocumentStatusField.Set(document, DocumentStatus.Out);

        document.Fields["_outReturn"] = true;
        Assert.True(DocumentStatusField.GetExpectReturn(document));
        document.Fields["_outReturn"] = "true";
        Assert.True(DocumentStatusField.GetExpectReturn(document));
        foreach (var other in new object?[] { false, "false", "yes", 1, "" })
        {
            document.Fields["_outReturn"] = other;
            Assert.False(DocumentStatusField.GetExpectReturn(document));
        }
    }

    [Theory]
    [InlineData(DocumentStatus.Draft, false, false)]
    [InlineData(DocumentStatus.Editing, false, false)]
    [InlineData(DocumentStatus.Done, false, false)]
    [InlineData(DocumentStatus.Out, false, true)]
    [InlineData(DocumentStatus.Out, true, false)]
    [InlineData(DocumentStatus.Obsolete, true, true)]
    public void A_obsolete_document_and_an_out_one_that_does_not_come_back_are_closed(DocumentStatus status, bool expectReturn, bool closed)
    {
        Assert.Equal(closed, DocumentStatusField.IsClosed(status, expectReturn));
    }

    [Theory]
    [InlineData(DocumentStatus.Draft, false, false, true)]
    [InlineData(DocumentStatus.Editing, false, false, true)]
    [InlineData(DocumentStatus.Done, false, false, false)]
    [InlineData(DocumentStatus.Out, false, true, false)]
    [InlineData(DocumentStatus.Out, true, false, true)]
    [InlineData(DocumentStatus.Obsolete, false, false, false)]
    [InlineData(DocumentStatus.Obsolete, true, false, false)]
    public void Finished_is_out_without_a_return_in_progress_is_open_work_and_done_and_obsolete_are_neither(
        DocumentStatus status, bool expectReturn, bool finished, bool inProgress)
    {
        Assert.Equal(finished, DocumentStatusField.IsFinished(status, expectReturn));
        Assert.Equal(inProgress, DocumentStatusField.IsInProgress(status, expectReturn));
    }

    private static Document WithStatus(DocumentStatus status, bool expectReturn = false)
    {
        var document = Project();
        DocumentStatusField.Set(document, status, status == DocumentStatus.Out ? new HandOff(null, null, expectReturn) : null);
        return document;
    }

    [Fact]
    public void A_set_of_documents_is_finished_when_some_went_out_for_good_and_none_in_progress()
    {
        Assert.True(DocumentStatusField.IsFinished([WithStatus(DocumentStatus.Done), WithStatus(DocumentStatus.Out)]));
        Assert.True(DocumentStatusField.IsFinished([WithStatus(DocumentStatus.Out)]));
    }

    [Fact]
    public void A_set_with_only_done_documents_is_not_finished_yet()
    {
        Assert.False(DocumentStatusField.IsFinished([WithStatus(DocumentStatus.Done)]));
        Assert.False(DocumentStatusField.IsFinished([WithStatus(DocumentStatus.Done), WithStatus(DocumentStatus.Obsolete)]));
    }

    [Fact]
    public void A_set_with_a_document_in_progress_is_not_finished()
    {
        Assert.False(DocumentStatusField.IsFinished([WithStatus(DocumentStatus.Done), WithStatus(DocumentStatus.Editing)]));
        Assert.False(DocumentStatusField.IsFinished([WithStatus(DocumentStatus.Done), WithStatus(DocumentStatus.Draft)]));
        Assert.False(DocumentStatusField.IsFinished([WithStatus(DocumentStatus.Done), WithStatus(DocumentStatus.Out, expectReturn: true)]));
    }

    [Fact]
    public void Obsolete_documents_are_ignored_and_an_empty_or_only_obsolete_set_is_not_finished()
    {
        Assert.True(DocumentStatusField.IsFinished([WithStatus(DocumentStatus.Out), WithStatus(DocumentStatus.Obsolete)]));
        Assert.False(DocumentStatusField.IsFinished([]));
        Assert.False(DocumentStatusField.IsFinished([WithStatus(DocumentStatus.Obsolete)]));
    }

    [Fact]
    public void An_old_moved_status_reads_as_a_draft_and_its_field_is_an_ordinary_one()
    {
        var document = Project();
        document.Fields["_status"] = "moved";
        document.Fields["_movedTo"] = "repo";

        Assert.Equal(DocumentStatus.Draft, DocumentStatusField.Get(document));
    }

    [Fact]
    public void The_hand_off_text_is_one_line_and_limited()
    {
        var document = Project();

        DocumentStatusField.Set(document, DocumentStatus.Out, new HandOff("a\r\nb" + new string('x', 1000), null, false));

        var text = DocumentStatusField.GetOutFor(document)!;
        Assert.DoesNotContain('\n', text);
        Assert.Equal(DocumentStatusField.MaxOutTextLength, text.Length);
    }

    // ---- Stale -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(DocumentStatus.Draft, 45, 45)]
    [InlineData(DocumentStatus.Editing, 30, 30)]
    [InlineData(DocumentStatus.Editing, 29, null)]
    [InlineData(DocumentStatus.Done, 400, null)]
    [InlineData(DocumentStatus.Out, 400, null)]
    [InlineData(DocumentStatus.Obsolete, 400, null)]
    public void Only_a_draft_or_an_editing_document_goes_stale(DocumentStatus status, int daysAgo, int? expected)
    {
        var now = new DateTime(2026, 11, 25, 12, 0, 0);
        var document = Project();
        document.Updated = now.AddDays(-daysAgo);
        DocumentStatusField.Set(document, status);

        Assert.Equal(expected, DocumentStatusField.StaleDays(document, now, 30));
    }

    [Fact]
    public void A_document_without_dates_is_never_stale()
    {
        Assert.Null(DocumentStatusField.StaleDays(Project(), DateTime.Now, 30));
    }

    // ---- Serializer --------------------------------------------------------------------------------------------

    [Fact]
    public void The_status_survives_a_save_and_a_load()
    {
        var serializer = new DocumentSerializer();
        var document = Project("Plan");
        document.Content = "text\n";
        DocumentStatusField.Set(document, DocumentStatus.Out, new HandOff("Review", "docs/plan.md", true));

        var text = serializer.Serialize(document);
        var loaded = serializer.Parse(text, "Plan");

        Assert.Contains("_status: out", text);
        Assert.Contains("_outFor: Review", text);
        Assert.Contains("_outTo: docs/plan.md", text);
        Assert.Contains("_outReturn: true", text);
        Assert.Equal(DocumentStatus.Out, DocumentStatusField.Get(loaded));
        Assert.Equal(new HandOff("Review", "docs/plan.md", true), DocumentStatusField.GetHandOff(loaded));
    }

    [Fact]
    public void A_draft_writes_no_status_field()
    {
        var text = new DocumentSerializer().Serialize(Project());

        Assert.DoesNotContain("_status", text);
    }

    [Fact]
    public void Reading_does_not_change_the_text_of_the_file()
    {
        var serializer = new DocumentSerializer();
        var text = serializer.Serialize(Project("Plan"));
        var loaded = serializer.Parse(text, "Plan");

        Assert.Equal(DocumentStatus.Draft, DocumentStatusField.Get(loaded));
        Assert.Equal(text, serializer.Serialize(loaded));
    }

    // ---- Search ------------------------------------------------------------------------------------------------

    private sealed class SearchFixture
    {
        public DocumentIndex Index { get; } = new(new FakeRepository());
        public SearchService Search { get; }
        public AdvancedSearchService Advanced { get; }

        public SearchFixture()
        {
            Search = new SearchService(Index);
            Advanced = new AdvancedSearchService(Index);
            Add("Alpha", DocumentStatus.Draft);
            Add("Beta", DocumentStatus.Editing);
            Add("Gamma", DocumentStatus.Done);
            Add("Delta", DocumentStatus.Out);
            Add("Zeta", DocumentStatus.Out, new HandOff("Review", "Marko", true));
            Add("Epsilon", DocumentStatus.Obsolete);
        }

        private void Add(string title, DocumentStatus status, HandOff? handOff = null)
        {
            var document = Project(title);
            DocumentStatusField.Set(document, status, handOff);
            Index.Update(document);
        }

        public static IReadOnlyList<string> Titles(IEnumerable<SearchResult> results) =>
            results.Select(r => r.Document!.Title).Order().ToList();
    }

    [Fact]
    public void A_closed_document_is_not_in_the_default_search_but_an_out_one_that_comes_back_is()
    {
        var f = new SearchFixture();

        Assert.Equal(["Alpha", "Beta", "Gamma", "Zeta"], SearchFixture.Titles(f.Search.Search(null)));
        Assert.Equal(
            ["Alpha", "Beta", "Gamma", "Zeta"],
            f.Advanced.Search(new AdvancedSearchCriteria()).Select(r => r.Result.Document!.Title).Order().ToList());
    }

    [Fact]
    public void Every_out_document_is_found_by_asking_for_its_status()
    {
        var f = new SearchFixture();

        Assert.Equal(["Delta", "Zeta"], SearchFixture.Titles(f.Search.Search("status:out")));
        Assert.Equal(["Delta", "Zeta"], SearchFixture.Titles(f.Search.Search("status:ou")));
    }

    [Fact]
    public void A_obsolete_document_is_found_by_asking_for_its_status()
    {
        var f = new SearchFixture();

        Assert.Equal(["Epsilon"], SearchFixture.Titles(f.Search.Search("status:obsolete")));
        Assert.Equal(["Epsilon"], f.Advanced.Search(new AdvancedSearchCriteria { Statuses = [DocumentStatus.Obsolete] })
            .Select(r => r.Result.Document!.Title).ToList());
    }

    [Fact]
    public void The_status_filter_works_in_the_text()
    {
        var f = new SearchFixture();

        Assert.Equal(["Beta"], SearchFixture.Titles(f.Search.Search("status:editing")));
        Assert.Equal(["Alpha"], SearchFixture.Titles(f.Search.Search("status:draft")));
        Assert.Equal(["Gamma"], SearchFixture.Titles(f.Search.Search("status:done")));
    }

    [Fact]
    public void The_status_filter_also_accepts_the_name_in_the_interface_language()
    {
        var before = Loc.Language;
        try
        {
            Loc.Initialize("hr");
            var f = new SearchFixture();

            Assert.Equal(["Beta"], SearchFixture.Titles(f.Search.Search("status:\"na uređivanju\"")));
            Assert.Equal(["Delta", "Zeta"], SearchFixture.Titles(f.Search.Search("status:predano")));
        }
        finally
        {
            Loc.Initialize(before);
        }
    }

    [Fact]
    public void The_status_criteria_limit_the_search_to_those_project_documents()
    {
        var f = new SearchFixture();

        var found = f.Advanced.Search(new AdvancedSearchCriteria { Statuses = [DocumentStatus.Editing, DocumentStatus.Out] });

        Assert.Equal(["Beta", "Delta", "Zeta"], found.Select(r => r.Result.Document!.Title).Order().ToList());
    }

    [Fact]
    public void Closed_documents_are_hidden_by_default_and_listed_when_the_criteria_include_them()
    {
        var f = new SearchFixture();

        var hidden = f.Advanced.Search(new AdvancedSearchCriteria()).Select(r => r.Result.Document?.Title).ToList();
        var shown = f.Advanced.Search(new AdvancedSearchCriteria { IncludeClosed = true }).Select(r => r.Result.Document?.Title).ToList();

        Assert.DoesNotContain("Epsilon", hidden);
        Assert.Contains("Epsilon", shown);
        Assert.Equal(hidden.Count + shown.Except(hidden).Count(), shown.Count); // nothing else changes
    }

    [Fact]
    public void A_status_search_finds_only_documents()
    {
        var f = new SearchFixture();

        var found = f.Advanced.Search(new AdvancedSearchCriteria { Statuses = [DocumentStatus.Draft] });

        Assert.All(found, r => Assert.NotNull(r.Result.Document));
    }
}
