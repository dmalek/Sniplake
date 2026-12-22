using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class TemplateManagementTests
{
    private sealed class Fixture : IDisposable
    {
        private readonly TempDirectory _temp = new();

        public Fixture()
        {
            Paths = new RootFolderPaths();
            Paths.Set(_temp.Path);
            new RootFolderService().EnsureStructureAsync(_temp.Path).GetAwaiter().GetResult();
            Assignments = new FolderTemplateAssignments(Paths);
            Service = new TemplateService(Paths, new DocumentSerializer(), Assignments);
        }

        public RootFolderPaths Paths { get; }
        public FolderTemplateAssignments Assignments { get; }
        public TemplateService Service { get; }

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task Create_MakesNumberedFilesFromTheNameAndStartsFromTheDefaultTemplate()
    {
        using var f = new Fixture();

        var first = await f.Service.CreateTemplateAsync("SQL query");
        var second = await f.Service.CreateTemplateAsync("SQL query");

        Assert.Equal("sql-query.md", first);
        Assert.Equal("sql-query-2.md", second);
        var listed = (await f.Service.ListAsync()).Templates.Where(t => t.FileName == first).ToList();
        Assert.Equal("SQL query", Assert.Single(listed).Name);
    }

    [Fact]
    public async Task CreatedTemplate_KeepsPlaceholders_AndCreatesDocuments()
    {
        using var f = new Fixture();
        var fileName = await f.Service.CreateTemplateAsync("Moj predlozak");
        var template = (await f.Service.ListAsync()).Templates.Single(t => t.FileName == fileName);

        var document = f.Service.CreateDocument(template, "Naslov", "A", "tekst");

        Assert.Equal("Naslov", document.Title);
        Assert.NotNull(document.Created);
        Assert.Equal("tekst", document.Content.Trim());
    }

    [Fact]
    public async Task SaveText_ThenReadText_RoundTripsExactly()
    {
        using var f = new Fixture();
        var fileName = await f.Service.CreateTemplateAsync("T");
        const string text = "---\n_name: Novi\n_tags: [a]\n---\n\nTijelo s {{content}}\n";

        await f.Service.SaveTextAsync(fileName, text);

        Assert.Equal(text, await f.Service.ReadTextAsync(fileName));
    }

    [Fact]
    public async Task ReadText_MissingFile_ReturnsNull()
    {
        using var f = new Fixture();

        Assert.Null(await f.Service.ReadTextAsync("nema.md"));
    }

    [Theory]
    [InlineData("../izvan.md")]
    [InlineData("a/b.md")]
    [InlineData("nema-nastavka")]
    [InlineData("")]
    public async Task FileNames_OutsideTemplatesOrNotMarkdown_AreRejected(string fileName)
    {
        using var f = new Fixture();

        await Assert.ThrowsAsync<ArgumentException>(() => f.Service.ReadTextAsync(fileName));
        await Assert.ThrowsAsync<ArgumentException>(() => f.Service.SaveTextAsync(fileName, "x"));
        await Assert.ThrowsAsync<ArgumentException>(() => f.Service.DeleteTemplateAsync(fileName));
    }

    [Fact]
    public void Validate_ReportsInvalidHeaders_AndAcceptsOtherText()
    {
        var service = new Fixture().Service;

        Assert.Null(service.Validate("---\n_name: Ok\n---\ntijelo"));
        Assert.Null(service.Validate("bez zaglavlja"));
        Assert.NotNull(service.Validate("---\n_title: [nezatvoreno\n---\n"));
    }

    [Fact]
    public async Task Rename_ChangesOnlyTheDisplayName()
    {
        using var f = new Fixture();
        var fileName = await f.Service.CreateTemplateAsync("Stari naziv");
        await f.Service.SaveTextAsync(fileName,
            "---\n_name: Stari naziv\n_tags: [sql]\nbaza: \"\"\n---\n\n```sql\n{{content}}\n```\n");

        await f.Service.RenameTemplateAsync(fileName, "  Novi naziv ");

        var template = (await f.Service.ListAsync()).Templates.Single(t => t.FileName == fileName);
        Assert.Equal("Novi naziv", template.Name);
        Assert.Equal(new[] { "_tags" }, template.Fields.Keys);
        Assert.Equal("```sql\n{{content}}\n```\n", template.Content);
    }

    [Fact]
    public async Task Rename_TemplateWithoutName_AddsOne()
    {
        using var f = new Fixture();
        var fileName = await f.Service.CreateTemplateAsync("T");
        await f.Service.SaveTextAsync(fileName, "samo tekst");

        await f.Service.RenameTemplateAsync(fileName, "Imenovan");

        Assert.Equal("Imenovan", (await f.Service.ListAsync()).Templates.Single(t => t.FileName == fileName).Name);
        Assert.Contains("samo tekst", await f.Service.ReadTextAsync(fileName));
    }

    [Fact]
    public async Task Delete_RemovesFileAndFolderAssignments()
    {
        using var f = new Fixture();
        var used = await f.Service.CreateTemplateAsync("Koristen");
        var other = await f.Service.CreateTemplateAsync("Drugi");
        await f.Assignments.SetAsync("P/SQL", used);
        await f.Assignments.SetAsync("P/SQL/Prod", used);
        await f.Assignments.SetAsync("P/Serveri", other);

        await f.Service.DeleteTemplateAsync(used);

        Assert.Null(await f.Service.ReadTextAsync(used));
        Assert.Null(await f.Assignments.GetAsync("P/SQL/Prod"));
        Assert.Equal(other, await f.Assignments.GetAsync("P/Serveri"));
    }

    [Fact]
    public async Task Delete_DefaultTemplate_IsRefused()
    {
        using var f = new Fixture();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => f.Service.DeleteTemplateAsync(RootFolderService.DefaultTemplateFileName));
        Assert.NotNull(await f.Service.ReadTextAsync(RootFolderService.DefaultTemplateFileName));
    }
}
