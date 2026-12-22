using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class TemplateServiceTests
{
    private const string SqlTemplate =
        "---\n_name: SQL query\n_title: \"{{title}}\"\n_tags: [sql]\n_created: \"{{now}}\"\n_updated: \"{{now}}\"\n" +
        "baza: \"\"\nprojekt: \"\"\nmapa: \"{{folder}}\"\n---\n\n```sql\n{{content}}\n```\n";

    private sealed class FixedTime(DateTime local) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)).ToUniversalTime();
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Local;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly TempDirectory _temp = new();

        public Fixture()
        {
            Paths = new RootFolderPaths();
            Paths.Set(_temp.Path);
            Directory.CreateDirectory(Paths.Templates);
            Directory.CreateDirectory(TestFolders.DocumentsPath(Paths));
            Assignments = new FolderTemplateAssignments(Paths);
            Service = new TemplateService(Paths, new DocumentSerializer(), Assignments,
                new FixedTime(new DateTime(2026, 11, 6, 10, 15, 30)));
        }

        public RootFolderPaths Paths { get; }
        public FolderTemplateAssignments Assignments { get; }
        public TemplateService Service { get; }

        public void WriteTemplate(string fileName, string text) =>
            File.WriteAllText(Path.Combine(Paths.Templates, fileName), text);

        public void Dispose() => _temp.Dispose();
    }

    [Fact]
    public async Task List_ReadsTemplatesSortedByName_AndReportsInvalidOnes()
    {
        using var f = new Fixture();
        f.WriteTemplate("sql-query.md", SqlTemplate);
        f.WriteTemplate("default.md", RootFolderService.DefaultTemplateText);
        f.WriteTemplate("no-name.md", "---\n_title: x\n---\nbody");
        f.WriteTemplate("broken.md", "---\n_title: [oops\n---\n");

        var result = await f.Service.ListAsync();

        Assert.Equal(new[] { "Default", "no-name", "SQL query" }, result.Templates.Select(t => t.Name));
        Assert.Equal("broken.md", Assert.Single(result.Errors).RelativePath);
    }

    [Fact]
    public async Task CreateDocument_ReplacesPlaceholdersInFieldsAndContent()
    {
        using var f = new Fixture();
        f.WriteTemplate("sql-query.md", SqlTemplate);
        var template = Assert.Single((await f.Service.ListAsync()).Templates);

        var document = f.Service.CreateDocument(template, "Pronađi duplikate", "SQL/MSSQL", "SELECT 1;");

        Assert.Equal("Pronađi duplikate", document.Title);
        Assert.Equal(new[] { "sql" }, document.Tags);
        Assert.Equal(new DateTime(2026, 11, 6, 10, 15, 30), document.Created);
        Assert.Equal(new DateTime(2026, 11, 6, 10, 15, 30), document.Updated);
        Assert.Equal("SQL/MSSQL", document.FolderPath);
        Assert.Null(document.FileName);
        Assert.DoesNotContain("baza", document.Fields.Keys); // custom template fields are not copied
        Assert.Equal("```sql\nSELECT 1;\n```\n", document.Content);
        Assert.DoesNotContain("_name", document.Fields.Keys);
    }

    [Fact]
    public async Task CreateDocument_WithoutInitialContent_LeavesContentPlaceholderEmpty()
    {
        using var f = new Fixture();
        f.WriteTemplate("sql-query.md", SqlTemplate);
        var template = Assert.Single((await f.Service.ListAsync()).Templates);

        var document = f.Service.CreateDocument(template, "T", "");

        Assert.Equal("```sql\n\n```\n", document.Content);
    }

    [Fact]
    public async Task CreateDocument_ReplacesDatePlaceholder_AndDoesNotRescanInsertedText()
    {
        using var f = new Fixture();
        f.WriteTemplate("t.md", "---\n_name: T\n---\n{{date}} {{content}} / {{title}}");
        var template = Assert.Single((await f.Service.ListAsync()).Templates);

        var document = f.Service.CreateDocument(template, "{{now}}", "", "{{title}}");

        Assert.Equal("2026-11-06 {{title}} / {{now}}", document.Content);
    }

    [Fact]
    public async Task GetForFolder_NoAssignment_UsesDefaultTemplateFile()
    {
        using var f = new Fixture();
        f.WriteTemplate("default.md", "---\n_name: Moja obična\n---\nx");

        var template = await f.Service.GetForFolderAsync("P/SQL");

        Assert.Equal("Moja obična", template.Name);
    }

    [Fact]
    public async Task GetForFolder_NoTemplatesAtAll_FallsBackToBuiltInDefault()
    {
        using var f = new Fixture();

        var template = await f.Service.GetForFolderAsync("P/Docs");

        Assert.Equal("Default", template.Name);
    }

    [Fact]
    public async Task GetForFolder_SubfoldersInheritNearestAssignment()
    {
        using var f = new Fixture();
        f.WriteTemplate("sql-query.md", SqlTemplate);
        f.WriteTemplate("server.md", "---\n_name: Server\n---\n");
        await f.Assignments.SetAsync("P/SQL", "sql-query.md");
        await f.Assignments.SetAsync("P/SQL/Serveri", "server.md");

        Assert.Equal("SQL query", (await f.Service.GetForFolderAsync("P/SQL/MSSQL/Indeksi")).Name);
        Assert.Equal("Server", (await f.Service.GetForFolderAsync("P/SQL/Serveri/Prod")).Name);
        Assert.Equal("Default", (await f.Service.GetForFolderAsync("P/C#")).Name);
        Assert.Equal("Default", (await f.Service.GetForFolderAsync("Q/SQL")).Name);
    }

    [Fact]
    public async Task GetForFolder_AssignedTemplateMissing_FallsBackToDefault()
    {
        using var f = new Fixture();
        await f.Assignments.SetAsync("P/SQL", "deleted.md");

        Assert.Equal("Default", (await f.Service.GetForFolderAsync("P/SQL")).Name);
    }

    [Fact]
    public async Task GetForFolder_AssignmentPointingOutsideTemplates_IsIgnored()
    {
        using var f = new Fixture();
        await f.Assignments.SetAsync("P/SQL", @"..\notes\secret.md");

        Assert.Equal("Default", (await f.Service.GetForFolderAsync("P/SQL")).Name);
    }

    [Fact]
    public async Task CreatedDocument_CanBeSavedAndReloaded()
    {
        using var f = new Fixture();
        f.WriteTemplate("sql-query.md", SqlTemplate);
        var template = Assert.Single((await f.Service.ListAsync()).Templates);
        var repo = new DocumentRepository(TestFolders.Documents(f.Paths), new DocumentSerializer());

        var document = f.Service.CreateDocument(template, "Spremi me", "SQL", "SELECT 2;");
        await repo.SaveAsync(document);
        var loaded = await repo.LoadAsync("SQL/spremi-me.md");

        Assert.Equal("Spremi me", loaded!.Title);
        Assert.Contains("SELECT 2;", loaded.Content);
    }
}
