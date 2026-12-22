using Sniplake.Core.Markdown;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentAuthorshipReaderTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTime Local { get; set; } = new(2026, 12, 14, 9, 0, 0);
        public override DateTimeOffset GetUtcNow() => new(TimeZoneInfo.ConvertTimeToUtc(Local), TimeSpan.Zero);
    }

    private sealed class Author(string name) : IDocumentAuthor
    {
        public string Name { get; } = name;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly TempDirectory _temp = new();
        private readonly DocumentSerializer _serializer = new();

        public Fixture()
        {
            Paths = new RootFolderPaths();
            Paths.Set(_temp.Path);
            Directory.CreateDirectory(ProjectFolder);
            Reader = new DocumentAuthorshipReader(History(HistoryAuthorKind.User));
        }

        public Clock Clock { get; } = new();
        public RootFolderPaths Paths { get; }
        public DocumentAuthorshipReader Reader { get; }
        public string ProjectFolder => Path.Combine(Paths.Projects, "CRM");

        public ProjectHistory History(HistoryAuthorKind kind) =>
            new(() => Paths.Projects, rootIsProject: false, _serializer, kind, Clock);

        public DocumentRepository Repository(HistoryAuthorKind kind, string author) =>
            new(FolderPathResolver.ForProjects(Paths), _serializer, Clock, author: new Author(author), history: History(kind));

        public Task<AuthorshipResult?> ReadAsync(Document document, DateTime? created = null) =>
            Reader.ReadAsync(ProjectFolder, DocumentId.Get(document)!, created);

        public static Document NewDocument(string content) => new() { FolderPath = "CRM", Title = "Spec", Content = content };

        public void Dispose() => _temp.Dispose();
    }

    private static string[] Authors(AuthorshipResult? result) => result!.Blocks.Select(b => b.Owner.Name).ToArray();

    [Fact]
    public async Task Blocks_are_attributed_to_the_author_of_the_version_that_wrote_them()
    {
        using var f = new Fixture();
        var document = Fixture.NewDocument("# Spec\n\nIntro.");
        await f.Repository(HistoryAuthorKind.User, "Dalibor").SaveAsync(document);

        f.Clock.Local = f.Clock.Local.AddHours(1);
        document.Content = "# Spec\n\nIntro.\n\nGoals by AI.";
        await f.Repository(HistoryAuthorKind.Mcp, "Claude").SaveAsync(document);

        var blocks = await f.ReadAsync(document);

        Assert.Equal(["Dalibor", "Dalibor", "Claude"], Authors(blocks));
        Assert.Equal([AuthorshipSource.User, AuthorshipSource.User, AuthorshipSource.Mcp], blocks!.Blocks.Select(b => b.Owner.Source).ToArray());
    }

    [Fact]
    public async Task A_later_version_is_applied_on_top_of_the_cached_result()
    {
        using var f = new Fixture();
        var document = Fixture.NewDocument("One.");
        await f.Repository(HistoryAuthorKind.User, "Dalibor").SaveAsync(document);
        Assert.Equal(["Dalibor"], Authors(await f.ReadAsync(document)));

        f.Clock.Local = f.Clock.Local.AddHours(1);
        document.Content = "One.\n\nTwo.";
        await f.Repository(HistoryAuthorKind.Mcp, "Cursor").SaveAsync(document);

        Assert.Equal(["Dalibor", "Cursor"], Authors(await f.ReadAsync(document)));
    }

    [Fact]
    public async Task A_save_that_merged_into_the_previous_version_is_still_read_correctly()
    {
        using var f = new Fixture();
        var repo = f.Repository(HistoryAuthorKind.User, "Dalibor");
        var document = Fixture.NewDocument("One.");
        await repo.SaveAsync(document);
        await f.ReadAsync(document); // cached for the first version, which the next save replaces

        f.Clock.Local = f.Clock.Local.AddMinutes(3);
        document.Content = "One.\n\nTwo.";
        await repo.SaveAsync(document);

        Assert.Equal(["Dalibor", "Dalibor"], Authors(await f.ReadAsync(document)));
    }

    [Fact]
    public async Task A_document_older_than_its_history_starts_with_blocks_of_unknown_authorship()
    {
        using var f = new Fixture();
        var document = Fixture.NewDocument("Old text.");
        await f.Repository(HistoryAuthorKind.User, "Dalibor").SaveAsync(document);

        f.Clock.Local = f.Clock.Local.AddHours(1);
        document.Content = "Old text.\n\nNew text.";
        await f.Repository(HistoryAuthorKind.Mcp, "Claude").SaveAsync(document);

        var blocks = await f.ReadAsync(document, created: f.Clock.Local.AddDays(-30));

        Assert.Equal([AuthorshipSource.BeforeHistory, AuthorshipSource.Mcp], blocks!.Blocks.Select(b => b.Owner.Source).ToArray());
    }

    [Fact]
    public async Task A_document_without_versions_gives_null()
    {
        using var f = new Fixture();

        Assert.Null(await f.Reader.ReadAsync(f.ProjectFolder, "no-such-document", null));
    }
}
