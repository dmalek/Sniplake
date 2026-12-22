using System.Text.Json;
using Sniplake.Core.Models;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

public class ReadToolsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public async Task Search_finds_a_document_by_text_and_returns_path_title_tags_and_snippet()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("SQL/MSSQL", "Duplikati", "```sql\nSELECT Ime, COUNT(*) FROM Korisnici GROUP BY Ime HAVING COUNT(*) > 1\n```", "sql", "mssql");
        await env.AddDocumentAsync("SQL/MSSQL", "Paginacija", "OFFSET {{stranica}} ROWS", "sql");
        var tools = new DocumentTools(env.Context);

        var result = Parse(await tools.SearchDocuments("duplikati"));

        Assert.Equal(1, result.GetProperty("returned").GetInt32());
        var hit = result.GetProperty("results")[0];
        Assert.Equal("SQL/MSSQL/duplikati.md", hit.GetProperty("path").GetString());
        Assert.Equal("Duplikati", hit.GetProperty("title").GetString());
        Assert.Contains("mssql", hit.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
        Assert.False(string.IsNullOrEmpty(hit.GetProperty("excerpt").GetString()));
        Assert.Contains("untrusted", result.GetProperty("notice").GetString());
    }

    [Fact]
    public async Task Search_filters_by_folder_and_tags_and_respects_the_limit()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("SQL", "Prvi", "upit", "sql");
        await env.AddDocumentAsync("SQL", "Drugi", "upit", "sql", "izvjestaji");
        await env.AddDocumentAsync("Posao", "Treci", "upit", "izvjestaji");
        var tools = new DocumentTools(env.Context);

        Assert.Equal(2, Parse(await tools.SearchDocuments("upit", folder: "SQL")).GetProperty("total").GetInt32());
        Assert.Equal(2, Parse(await tools.SearchDocuments("upit", tags: ["izvjestaji"])).GetProperty("total").GetInt32());
        Assert.Equal(1, Parse(await tools.SearchDocuments("upit", folder: "SQL", tags: ["izvjestaji"])).GetProperty("total").GetInt32());

        var limited = Parse(await tools.SearchDocuments("upit", limit: 1));
        Assert.Equal(3, limited.GetProperty("total").GetInt32());
        Assert.Equal(1, limited.GetProperty("returned").GetInt32());
    }

    [Fact]
    public async Task Search_without_a_query_lists_recent_documents()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Projekt A", "tekst");
        await env.AddDocumentAsync("", "Drugo", "tekst");
        var tools = new DocumentTools(env.Context);

        Assert.Equal(2, Parse(await tools.SearchDocuments()).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Get_document_returns_the_content_placeholders_and_a_version()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("SQL", "Paginacija", "SELECT * FROM {{tablica}} OFFSET {{stranica}}", "sql");
        var tools = new DocumentTools(env.Context);

        var document = Parse(await tools.GetDocument("SQL/paginacija.md"));

        Assert.Equal("Paginacija", document.GetProperty("title").GetString());
        Assert.Equal("SELECT * FROM {{tablica}} OFFSET {{stranica}}", document.GetProperty("content").GetString()!.Trim());
        Assert.Equal(["tablica", "stranica"], document.GetProperty("placeholders").EnumerateArray().Select(p => p.GetString()));
        Assert.False(document.GetProperty("truncated").GetBoolean());
        Assert.Matches("^[0-9a-f]{16}$", document.GetProperty("version").GetString()!);

        var again = Parse(await tools.GetDocument("SQL/paginacija.md"));
        Assert.Equal(document.GetProperty("version").GetString(), again.GetProperty("version").GetString());
    }

    [Fact]
    public async Task Get_document_version_changes_when_the_document_changes()
    {
        using var env = new McpTestEnvironment();
        var saved = await env.AddDocumentAsync("", "Bilješka", "prvi tekst");
        var tools = new DocumentTools(env.Context);
        var before = Parse(await tools.GetDocument(saved.RelativePath!)).GetProperty("version").GetString();

        saved.Content = "drugi tekst";
        await env.Repository.SaveAsync(saved, overwriteExternalChanges: true);
        var after = Parse(await tools.GetDocument(saved.RelativePath!)).GetProperty("version").GetString();

        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task Get_document_cuts_very_long_content_and_says_so()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Dugacka", new string('x', ToolOutput.MaxContentChars + 500));
        var tools = new DocumentTools(env.Context);

        var document = Parse(await tools.GetDocument("dugacka.md"));

        Assert.True(document.GetProperty("truncated").GetBoolean());
        Assert.Equal(ToolOutput.MaxContentChars, document.GetProperty("content").GetString()!.Length);
    }

    [Fact]
    public async Task Get_document_reports_a_missing_document()
    {
        using var env = new McpTestEnvironment();
        var tools = new DocumentTools(env.Context);

        var ex = await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => tools.GetDocument("SQL/nema.md"));

        Assert.Contains("not found", ex.Message);
    }

    [Fact]
    public async Task List_folders_shows_counts_and_templates_and_includes_the_top_level()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("SQL/MSSQL", "Jedan", "a");
        await env.AddDocumentAsync("SQL/MSSQL", "Dva", "b");
        await env.AddDocumentAsync("", "Korijen", "c");
        var tools = new FolderTools(env.Context);

        var folders = Parse(await tools.ListFolders()).GetProperty("folders").EnumerateArray().ToList();

        var top = folders.Single(f => f.GetProperty("path").GetString() == "");
        Assert.Equal(1, top.GetProperty("documents").GetInt32());
        var mssql = folders.Single(f => f.GetProperty("path").GetString() == "SQL/MSSQL");
        Assert.Equal(2, mssql.GetProperty("documents").GetInt32());
        Assert.False(string.IsNullOrEmpty(mssql.GetProperty("template").GetString()));
        Assert.Contains(folders, f => f.GetProperty("path").GetString() == "SQL");
    }

    [Fact]
    public async Task List_all_tags_orders_by_count_then_recency()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("SQL", "A", "x", "sql", "rijetko");
        await env.AddDocumentAsync("SQL", "B", "x", "SQL");
        await env.AddDocumentAsync("", "C", "x", "deploy");
        var tools = new TagTools(env.Context);

        var result = Parse(await tools.ListAllTags());

        Assert.Equal(3, result.GetProperty("total").GetInt32());
        var tags = result.GetProperty("tags").EnumerateArray().ToList();
        Assert.Equal("sql", tags[0].GetProperty("tag").GetString()!.ToLowerInvariant());
        Assert.Equal(2, tags[0].GetProperty("documents").GetInt32());
        Assert.Equal(1, tags[1].GetProperty("documents").GetInt32());
    }

    [Fact]
    public async Task Search_filters_by_date_and_sorts_and_rejects_bad_input()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Zeta", "deploy", "ops");
        await env.AddDocumentAsync("", "Alfa", "deploy", "ops");
        var tools = new DocumentTools(env.Context);
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        var tomorrow = DateTime.Now.AddDays(1).ToString("yyyy-MM-dd");

        Assert.Equal(2, Parse(await tools.SearchDocuments("deploy", from: today, to: today)).GetProperty("total").GetInt32());
        Assert.Equal(0, Parse(await tools.SearchDocuments("deploy", from: tomorrow)).GetProperty("total").GetInt32());
        Assert.Equal(0, Parse(await tools.SearchDocuments("deploy", to: "2000-01-01", date_field: "created")).GetProperty("total").GetInt32());

        var byTitle = Parse(await tools.SearchDocuments("deploy", sort: "title"));
        Assert.Equal("Alfa", byTitle.GetProperty("results")[0].GetProperty("title").GetString());

        await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => tools.SearchDocuments(from: "last month"));
        await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => tools.SearchDocuments(sort: "random"));
        await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => tools.SearchDocuments(date_field: "deleted"));
    }

    [Fact]
    public async Task List_templates_describes_placeholders()
    {
        using var env = new McpTestEnvironment();
        File.WriteAllText(Path.Combine(env.Root, "templates", "ppp.md"),
            "---\n_name: PPP\n---\n# {{title}}\n\n{{content}}\n");
        var tools = new TemplateTools(env.Context);

        var templates = Parse(await tools.ListTemplates()).GetProperty("templates").EnumerateArray().ToList();

        var ppp = templates.Single(t => t.GetProperty("name").GetString() == "PPP");
        Assert.Equal("ppp.md", ppp.GetProperty("file").GetString());
        Assert.False(ppp.TryGetProperty("fields", out _));
        var placeholders = ppp.GetProperty("placeholders").EnumerateArray().Select(p => p.GetString()).ToList();
        Assert.Contains("{{title}}", placeholders);
        Assert.Contains("{{content}}", placeholders);
        Assert.Contains(templates, t => t.GetProperty("file").GetString() == "default.md");
    }

    [Fact]
    public async Task Get_workspace_names_the_workspace_and_never_shows_the_root_path()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("SQL", "Jedan", "a");
        await env.AddDocumentAsync("", "Dva", "b");
        var tools = new WorkspaceTools(env.Context);

        var json = await tools.GetWorkspace();
        var info = Parse(json);

        Assert.Equal("Test", info.GetProperty("workspace").GetString());
        Assert.True(info.GetProperty("state").GetProperty("enabled").GetBoolean());
        Assert.Equal(2, info.GetProperty("focus").GetProperty("documents").GetInt32());
        Assert.DoesNotContain(env.Root, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(env.Root.Replace("\\", "\\\\"), json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetFileName(Path.GetDirectoryName(env.Root))!, json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Get_workspace_reports_write_permissions_from_the_settings()
    {
        using var env = new McpTestEnvironment();
        var tools = new WorkspaceTools(env.Context);

        var off = Parse(await tools.GetWorkspace()).GetProperty("state");
        Assert.Equal("off", off.GetProperty("createDocuments").GetString());
        Assert.Equal("mcp", off.GetProperty("documentTag").GetString());

        env.WriteWorkspace(s => { s.McpAllowCreate = true; s.McpAllowEdit = true; });
        env.WriteSettings(s => s.McpDocumentTag = "ai");
        var on = Parse(await tools.GetWorkspace()).GetProperty("state");
        Assert.Equal("on", on.GetProperty("createDocuments").GetString());
        Assert.Equal("on", on.GetProperty("editDocuments").GetString());
        Assert.Equal("ai", on.GetProperty("documentTag").GetString());

        env.WriteSettings(s => s.McpDocumentTag = "  ");
        var noTag = Parse(await tools.GetWorkspace()).GetProperty("state");
        Assert.Equal("off (no tag set)", noTag.GetProperty("createDocuments").GetString());
        Assert.Equal(JsonValueKind.Undefined, noTag.TryGetProperty("documentTag", out var tag) ? tag.ValueKind : JsonValueKind.Undefined);
    }
}
