using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class DocumentServiceTests
{
    private sealed class Fixture : IDisposable
    {
        private readonly TempDirectory _temp = new();

        public Fixture()
        {
            Paths = new RootFolderPaths();
            Paths.Set(_temp.Path);
            new RootFolderService().EnsureStructureAsync(_temp.Path).GetAwaiter().GetResult();

            var resolver = TestFolders.Documents(Paths);
            var serializer = new DocumentSerializer();
            Assignments = new FolderTemplateAssignments(Paths);
            Templates = new TemplateService(Paths, serializer, Assignments);
            Repository = new DocumentRepository(resolver, serializer);
            Index = new DocumentIndex(Repository);
            Service = new DocumentService(Templates, Repository, new DocumentFolderService(resolver, Assignments), Index);
        }

        public RootFolderPaths Paths { get; }
        public FolderTemplateAssignments Assignments { get; }
        public TemplateService Templates { get; }
        public DocumentRepository Repository { get; }
        public DocumentIndex Index { get; }
        public DocumentService Service { get; }

        public IEnumerable<string?> IndexedPaths => Index.Documents.Select(n => n.Document.RelativePath);

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task Create_UsesFolderTemplate_AndAddsToIndex()
    {
        using var f = new Fixture();
        File.WriteAllText(Path.Combine(f.Paths.Templates, "sql.md"),
            "---\n_name: SQL\n_title: \"{{title}}\"\n_tags: [sql]\nbaza: \"\"\n---\n\n```sql\n{{content}}\n```\n");
        await f.Assignments.SetAsync("SQL/MSSQL", "sql.md");

        var document = await f.Service.CreateAsync("SQL/MSSQL", "Novi upit");

        Assert.Equal("SQL/MSSQL/novi-upit.md", document.RelativePath);
        Assert.Equal(new[] { "sql" }, document.Tags);
        Assert.Equal(new[] { "SQL/MSSQL/novi-upit.md" }, f.IndexedPaths);
    }

    [Fact]
    public async Task Create_WithExplicitTemplate_OverridesFolderDefault()
    {
        using var f = new Fixture();
        File.WriteAllText(Path.Combine(f.Paths.Templates, "sql.md"), "---\n_name: SQL\n_tags: [sql]\n---\n");
        var sql = Assert.Single((await f.Templates.ListAsync()).Templates, t => t.FileName == "sql.md");

        var document = await f.Service.CreateAsync("", "T", sql);

        Assert.Equal(new[] { "sql" }, document.Tags);
    }

    [Fact]
    public async Task Rename_RenamesFileAndKeepsIndexInSync()
    {
        using var f = new Fixture();
        await f.Service.CreateAsync("A", "Stari");

        var renamed = await f.Service.RenameAsync("A/stari.md", "Novi");

        Assert.Equal("A/novi.md", renamed.RelativePath);
        Assert.Equal(new[] { "A/novi.md" }, f.IndexedPaths);
        Assert.Equal("Novi", Assert.Single(f.Index.Documents).Document.Title);
    }

    [Fact]
    public async Task Move_MovesFileAndKeepsIndexInSync()
    {
        using var f = new Fixture();
        await f.Service.CreateAsync("A", "Upit");

        var moved = await f.Service.MoveAsync("A/upit.md", "B/C");

        Assert.Equal("B/C/upit.md", moved.RelativePath);
        Assert.Equal(new[] { "B/C/upit.md" }, f.IndexedPaths);
        Assert.False(File.Exists(Path.Combine(TestFolders.DocumentsPath(f.Paths), "A", "upit.md")));
    }

    [Fact]
    public async Task Delete_RemovesFileAndIndexEntry()
    {
        using var f = new Fixture();
        await f.Service.CreateAsync("", "Za brisanje");

        await f.Service.DeleteAsync("za-brisanje.md");

        Assert.Empty(f.Index.Documents);
        Assert.Empty(Directory.GetFiles(TestFolders.DocumentsPath(f.Paths), "*.md"));
    }

    [Fact]
    public async Task Operations_OnMissingDocument_Throw()
    {
        using var f = new Fixture();

        await Assert.ThrowsAsync<FileNotFoundException>(() => f.Service.RenameAsync("nope.md", "X"));
        await Assert.ThrowsAsync<FileNotFoundException>(() => f.Service.MoveAsync("nope.md", "A"));
        await Assert.ThrowsAsync<FileNotFoundException>(() => f.Service.DeleteAsync("nope.md"));
    }
}
