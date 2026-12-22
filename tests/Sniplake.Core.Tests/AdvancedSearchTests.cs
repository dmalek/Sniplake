using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class AdvancedSearchTests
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

    private readonly DocumentIndex _index = new(new FakeRepository());
    private readonly AdvancedSearchService _search;

    public AdvancedSearchTests()
    {
        _search = new AdvancedSearchService(_index);
    }

    private Document Add(string path, string title, string content = "", string[]? tags = null,
        DateTime? updated = null, DateTime? created = null, params (string Name, object Value)[] fields)
    {
        var slash = path.LastIndexOf('/');
        var document = new Document
        {
            FolderPath = slash < 0 ? "" : path[..slash],
            FileName = path[(slash + 1)..],
            Title = title,
            Content = content,
            Tags = (tags ?? []).ToList(),
            Updated = updated,
            Created = created,
        };
        foreach (var (name, value) in fields)
        {
            document.Fields[name] = value;
        }
        _index.Update(document);
        return document;
    }

    private IReadOnlyList<string> Titles(AdvancedSearchCriteria criteria) =>
        _search.Search(criteria).Select(r => r.Result.Document!.Title).ToList();

    private static AdvancedSearchCriteria Documents(string text, SearchIn within = SearchIn.All) =>
        new() { Text = text, In = within };

    [Fact]
    public void SearchIn_LimitsWhereTermsAreLookedFor()
    {
        Add("a.md", "Join title");
        Add("b.md", "Other", content: "a join here");
        Add("c.md", "Tagged", tags: ["join"]);

        Assert.Equal(["Join title"], Titles(Documents("join", SearchIn.Title)));
        Assert.Equal(["Other"], Titles(Documents("join", SearchIn.Content)));
        Assert.Equal(["Tagged"], Titles(Documents("join", SearchIn.Tags)));
        Assert.Equal(3, Titles(Documents("join")).Count);
        Assert.Equal(2, Titles(Documents("join", SearchIn.Title | SearchIn.Content)).Count);
    }

    [Fact]
    public void SearchIn_Folder()
    {
        Add("SQL/a.md", "A");
        Add("b.md", "B", content: "alpha");

        Assert.Equal(["A"], Titles(Documents("sql", SearchIn.Folder)));
        Assert.Empty(Titles(Documents("sql", SearchIn.Title)));
    }

    [Fact]
    public void TermMode_AllNeedsEveryTerm_AnyNeedsOne()
    {
        Add("a.md", "Join users");
        Add("b.md", "Join");
        Add("c.md", "Users");

        Assert.Equal(["Join users"], Titles(Documents("join users")));

        var any = Titles(new AdvancedSearchCriteria { Text = "join users", TermMode = SearchTermMode.Any });
        Assert.Equal(3, any.Count);
        Assert.Equal("Join users", any[0]); // matches more terms, so it comes first
    }

    [Fact]
    public void WholeWords_DoesNotMatchInsideAWord()
    {
        Add("a.md", "MySQL guide");
        Add("b.md", "SQL guide");

        Assert.Equal(2, Titles(Documents("sql")).Count);
        Assert.Equal(["SQL guide"], Titles(new AdvancedSearchCriteria { Text = "sql", WholeWords = true }));
    }

    [Fact]
    public void Tags_AllOrAny()
    {
        Add("a.md", "Both", tags: ["sql", "indeks"]);
        Add("b.md", "One", tags: ["sql"]);
        Add("c.md", "None", tags: ["linq"]);

        var all = new AdvancedSearchCriteria { Tags = ["SQL", "Indeks"], RequireAllTags = true };
        var any = new AdvancedSearchCriteria { Tags = ["sql", "linq"], RequireAllTags = false };

        Assert.Equal(["Both"], Titles(all));
        Assert.Equal(3, Titles(any).Count);
    }

    [Fact]
    public void Folder_WithAndWithoutSubfolders()
    {
        Add("SQL/a.md", "Top");
        Add("SQL/MSSQL/b.md", "Sub");
        Add("Other/c.md", "Elsewhere");

        var withSub = new AdvancedSearchCriteria { Folder = "SQL" };
        var without = new AdvancedSearchCriteria { Folder = "SQL", IncludeSubfolders = false };

        Assert.Equal(["Sub", "Top"], Titles(withSub).Order());
        Assert.Equal(["Top"], Titles(without));
    }

    [Fact]
    public void DateRange_UsesUpdatedOrCreated_AndIsInclusive()
    {
        Add("a.md", "Old", updated: new DateTime(2026, 1, 10, 23, 0, 0), created: new DateTime(2025, 5, 1));
        Add("b.md", "Mid", updated: new DateTime(2026, 3, 15, 8, 0, 0), created: new DateTime(2026, 3, 1));
        Add("c.md", "Undated");

        var updated = new AdvancedSearchCriteria
        {
            From = new DateTime(2026, 1, 10), To = new DateTime(2026, 3, 15),
        };
        var created = new AdvancedSearchCriteria
        {
            DateKind = SearchDateKind.Created, From = new DateTime(2026, 1, 1),
        };

        Assert.Equal(["Mid", "Old"], Titles(updated).Order());
        Assert.Equal(["Mid"], Titles(created));
    }

    [Fact]
    public void Sort_ByUpdated_PutsUndatedLast_AndCanBeReversed()
    {
        Add("a.md", "A", updated: new DateTime(2026, 1, 1));
        Add("b.md", "B", updated: new DateTime(2026, 6, 1));
        Add("c.md", "C");

        var ascending = new AdvancedSearchCriteria { Sort = AdvancedSortOrder.Updated };
        var descending = new AdvancedSearchCriteria { Sort = AdvancedSortOrder.Updated, Descending = true };

        Assert.Equal(["A", "B", "C"], Titles(ascending));
        Assert.Equal(["B", "A", "C"], Titles(descending));
    }

    [Fact]
    public void Sort_ByTitle()
    {
        Add("b.md", "Beta");
        Add("a.md", "alpha");

        Assert.Equal(["alpha", "Beta"], Titles(new AdvancedSearchCriteria { Sort = AdvancedSortOrder.Title }));
        Assert.Equal(["Beta", "alpha"], Titles(new AdvancedSearchCriteria { Sort = AdvancedSortOrder.Title, Descending = true }));
    }

    [Fact]
    public void Relevance_RanksTitleBeforeContent()
    {
        Add("a.md", "Other", content: "join");
        Add("b.md", "Join");

        Assert.Equal(["Join", "Other"], Titles(Documents("join")));
    }

    [Fact]
    public void Result_TellsWhereTermsWereFound_AndGivesASnippet()
    {
        Add("a.md", "Join", content: "some text before the join keyword and more", tags: ["x"]);

        var result = Assert.Single(_search.Search(Documents("join")));

        Assert.Equal(SearchIn.Title | SearchIn.Content, result.MatchedIn);
        Assert.Contains("join keyword", result.Snippet);
    }

    [Fact]
    public void Filters_OfTheFreeText_StillWork()
    {
        Add("a.md", "A", tags: ["sql"]);
        Add("b.md", "B", tags: ["linq"]);

        Assert.Equal(["A"], Titles(Documents("tag:sql")));
    }

    [Fact]
    public void EmptyCriteria_ReturnsEverythingInScope()
    {
        Add("a.md", "A");

        Assert.Single(Titles(new AdvancedSearchCriteria { }));
        Assert.Single(Titles(new AdvancedSearchCriteria()));
    }

    [Fact]
    public void AvailableTagsAndFolders_AreDistinctAndSorted()
    {
        Add("SQL/MSSQL/a.md", "A", tags: ["sql", "Indeks"]);
        Add("SQL/b.md", "B", tags: ["SQL"]);

        Assert.Equal(["Indeks", "sql"], _search.GetTags());
        Assert.Equal(["SQL", "SQL/MSSQL"], _search.GetFolders());
    }
}
