using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class SearchQueryTests
{
    private static SearchQuery Parse(string? text) => SearchQuery.Parse(text);

    [Fact]
    public void Parse_SplitsPlainTermsAndNormalizesThem()
    {
        var query = Parse("  Čaša   SELECT ");

        Assert.Equal(new[] { "casa", "select" }, query.Terms);
        Assert.Empty(query.Filters);
    }

    [Fact]
    public void Parse_QuotesGroupWords()
    {
        var query = Parse("\"group by\" count");

        Assert.Equal(new[] { "group by", "count" }, query.Terms);
    }

    [Fact]
    public void Parse_BuiltInFilters()
    {
        var query = Parse("tag:sql mapa:SQL/MSSQL naslov:join title:x");

        Assert.Equal(
            new[] { SearchFilterKind.Tag, SearchFilterKind.Folder, SearchFilterKind.Title, SearchFilterKind.Title },
            query.Filters.Select(f => f.Kind));
        Assert.Equal("sql/mssql", query.Filters[1].Value);
        Assert.Empty(query.Terms);
    }

    [Fact]
    public void Parse_FilterValueMayBeQuoted_AndEmptyFilterIsIgnoredWhileTyping()
    {
        var query = Parse("naslov:\"moj projekt\" tag:");

        Assert.Equal("moj projekt", Assert.Single(query.Filters).Value);
        Assert.Empty(query.Terms);
    }

    [Fact]
    public void Parse_UrlLikeTokensStayPlainText()
    {
        Assert.Equal(new[] { "http://example.com" }, Parse("http://example.com").Terms);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_EmptyQuery_IsEmpty(string? text) => Assert.True(Parse(text).IsEmpty);
}

public class DocumentIndexTests
{
    private sealed class FakeRepository : IDocumentRepository
    {
        public Dictionary<string, Document> Documents { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Broken { get; } = new();

        public Task<DocumentLoadResult> LoadAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new DocumentLoadResult(
                Documents.Values.ToList(), Broken.Select(p => new DocumentLoadError(p, "broken")).ToList()));

        public Task<Document?> LoadAsync(string relativePath, CancellationToken cancellationToken = default)
        {
            if (Broken.Contains(relativePath))
            {
                throw new DocumentFormatException("broken");
            }
            return Task.FromResult(Documents.GetValueOrDefault(relativePath));
        }

        public Task SaveAsync(Document document, bool overwriteExternalChanges = false, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task DeleteAsync(Document document, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task MoveAsync(Document document, string newFolderPath, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task RenameAsync(Document document, string newTitle, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private static Document Make(string path, string title = "T")
    {
        var slash = path.LastIndexOf('/');
        return new Document
        {
            FolderPath = slash < 0 ? "" : path[..slash],
            FileName = path[(slash + 1)..],
            Title = title,
        };
    }

    [Fact]
    public async Task Reload_ReplacesIndexContents_AndKeepsErrors()
    {
        var repo = new FakeRepository();
        repo.Documents["a.md"] = Make("a.md");
        repo.Broken.Add("bad.md");
        var index = new DocumentIndex(repo);

        await index.ReloadAsync();
        repo.Documents.Clear();
        repo.Documents["b.md"] = Make("b.md");
        await index.ReloadAsync();

        Assert.Equal("b.md", Assert.Single(index.Documents).Document.RelativePath);
        Assert.Equal("bad.md", Assert.Single(index.Errors).RelativePath);
    }

    [Fact]
    public async Task Refresh_AddsUpdatesAndRemovesSingleDocuments()
    {
        var repo = new FakeRepository();
        var index = new DocumentIndex(repo);
        var changes = 0;
        index.Changed += (_, _) => changes++;

        repo.Documents["SQL/a.md"] = Make("SQL/a.md", "Prvi");
        await index.RefreshAsync("SQL/a.md");
        Assert.Equal("Prvi", Assert.Single(index.Documents).Document.Title);

        repo.Documents["SQL/a.md"] = Make("SQL/a.md", "Drugi");
        await index.RefreshAsync("sql/A.md"); // paths are case-insensitive
        Assert.Equal("Drugi", Assert.Single(index.Documents).Document.Title);

        repo.Documents.Remove("SQL/a.md");
        await index.RefreshAsync("SQL/a.md");
        Assert.Empty(index.Documents);
        Assert.Equal(3, changes);
    }

    [Fact]
    public async Task Refresh_InvalidDocument_IsRemovedFromIndexAndReported()
    {
        var repo = new FakeRepository();
        repo.Documents["a.md"] = Make("a.md");
        var index = new DocumentIndex(repo);
        await index.ReloadAsync();

        repo.Broken.Add("a.md");
        await index.RefreshAsync("a.md");

        Assert.Empty(index.Documents);
        Assert.Equal("a.md", Assert.Single(index.Errors).RelativePath);
    }

    [Fact]
    public async Task UpdateAndRemove_KeepIndexInSyncWithoutDisk()
    {
        var index = new DocumentIndex(new FakeRepository());

        index.Update(Make("SQL/Prod/a.md"));
        index.Update(Make("SQL/b.md"));
        index.Update(Make("C#/c.md"));
        Assert.Equal(3, index.Documents.Count);

        index.Remove("SQL", isFolder: true);
        Assert.Equal("C#/c.md", Assert.Single(index.Documents).Document.RelativePath);

        index.Remove("C#/c.md");
        Assert.Empty(index.Documents);
        await Task.CompletedTask;
    }

    [Fact]
    public void Update_UnsavedDocument_IsRejected()
    {
        var index = new DocumentIndex(new FakeRepository());

        Assert.Throws<ArgumentException>(() => index.Update(new Document { Title = "x" }));
    }
}

public class SearchServiceTests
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
    private readonly SearchService _search;

    public SearchServiceTests()
    {
        _search = new SearchService(_index);
    }

    private Document Add(string path, string title, string content = "", string[]? tags = null,
        params (string Name, object Value)[] fields)
    {
        var slash = path.LastIndexOf('/');
        var document = new Document
        {
            FolderPath = slash < 0 ? "" : path[..slash],
            FileName = path[(slash + 1)..],
            Title = title,
            Content = content,
            Tags = (tags ?? []).ToList(),
        };
        foreach (var (name, value) in fields)
        {
            document.Fields[name] = value;
        }
        _index.Update(document);
        return document;
    }

    private IEnumerable<string> Titles(string query) =>
        _search.Search(query).Select(r => r.Document!.Title);

    [Fact]
    public void Results_AreRankedTitleThenTagsThenContent()
    {
        Add("c.md", "In content", content: "uses join here");
        Add("t.md", "In tags", tags: ["join"]);
        Add("n.md", "Join in title");

        Assert.Equal(new[] { "Join in title", "In tags", "In content" }, Titles("join"));
    }

    [Fact]
    public void FolderPath_IsRankedBelowTagsAndAboveContent()
    {
        Add("SQL/MSSQL/a.md", "Indeksi");
        Add("x.md", "Other", content: "mssql");

        Assert.Equal(new[] { "Indeksi", "Other" }, Titles("mssql"));
    }

    [Fact]
    public void AllTermsMustMatch_AndRankIsTheWeakestTerm()
    {
        Add("a.md", "Join users", content: "x");
        Add("b.md", "Join", content: "users");
        Add("c.md", "Only join");

        // "a" has both in the title, "b" has "users" only in the content, "c" lacks "users".
        Assert.Equal(new[] { "Join users", "Join" }, Titles("join users"));
    }

    [Fact]
    public void TagAndFolderFilters_Work()
    {
        Add("SQL/MSSQL/a.md", "A", tags: ["sql", "indeks"]);
        Add("SQL/b.md", "B", tags: ["sql"]);
        Add("C#/c.md", "C", tags: ["linq"]);

        Assert.Equal(new[] { "A", "B" }, Titles("tag:sql"));
        Assert.Equal(new[] { "A" }, Titles("mapa:SQL/MSSQL"));
        Assert.Equal(new[] { "A" }, Titles("tag:sql tag:indeks"));
    }

    [Fact]
    public void SearchIgnoresCaseAndDiacritics()
    {
        Add("a.md", "Čaša vode", content: "Žlica");

        Assert.Single(Titles("CASA"));
        Assert.Single(Titles("zlica"));
        Assert.Single(Titles("čaša"));
    }

    [Fact]
    public void EmptyQuery_ReturnsAllDocumentsSortedByTitle()
    {
        Add("b.md", "Beta");
        Add("a.md", "Alpha");

        Assert.Equal(new[] { "Alpha", "Beta" }, Titles(""));
    }

    [Fact]
    public void Index_ReflectsUpdatesAfterEdits()
    {
        var document = Add("a.md", "Old title");
        Assert.Empty(Titles("new"));

        document.Title = "New title";
        _index.Update(document);

        Assert.Equal(new[] { "New title" }, Titles("new"));
    }
}
