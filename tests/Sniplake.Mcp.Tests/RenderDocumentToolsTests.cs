using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

public class RenderDocumentToolsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static List<string?> Names(JsonElement array) => array.EnumerateArray().Select(n => n.GetString()).ToList();

    [Fact]
    public async Task Fills_every_placeholder_and_returns_the_finished_text()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("SQL", "Paginacija", "```sql\nSELECT * FROM {{tablica}} ORDER BY Id OFFSET ({{stranica}} - 1) * 20 ROWS\n```");
        var tools = new RenderDocumentTools(env.Context);

        var result = Parse(await tools.RenderDocument("SQL/paginacija.md",
            new() { ["tablica"] = "Korisnici", ["stranica"] = "3" }));

        Assert.True(result.GetProperty("complete").GetBoolean());
        // A document that is one code block gives only the code.
        Assert.Equal("SELECT * FROM Korisnici ORDER BY Id OFFSET (3 - 1) * 20 ROWS", result.GetProperty("text").GetString());
        Assert.Equal(["tablica", "stranica"], Names(result.GetProperty("placeholders")));
    }

    [Fact]
    public async Task Missing_values_give_a_list_and_no_partial_text()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Upit", "SELECT {{kolona}} FROM {{tablica}}");
        var tools = new RenderDocumentTools(env.Context);

        var result = Parse(await tools.RenderDocument("upit.md", new() { ["tablica"] = "Narudzbe" }));

        Assert.False(result.GetProperty("complete").GetBoolean());
        Assert.Equal(["kolona"], Names(result.GetProperty("missing")));
        Assert.False(result.TryGetProperty("text", out _));

        var none = Parse(await tools.RenderDocument("upit.md"));
        Assert.Equal(["kolona", "tablica"], Names(none.GetProperty("missing")));
    }

    [Fact]
    public async Task An_empty_value_counts_as_given()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Upit", "SELECT * FROM T{{sufiks}}");
        var tools = new RenderDocumentTools(env.Context);

        var result = Parse(await tools.RenderDocument("upit.md", new() { ["sufiks"] = "" }));

        Assert.True(result.GetProperty("complete").GetBoolean());
        Assert.Equal("SELECT * FROM T", result.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Values_that_are_not_used_are_reported_and_names_are_case_sensitive()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Upit", "SELECT * FROM {{tablica}}");
        var tools = new RenderDocumentTools(env.Context);

        var result = Parse(await tools.RenderDocument("upit.md", new() { ["Tablica"] = "X", ["suvisno"] = "Y" }));

        Assert.False(result.GetProperty("complete").GetBoolean());
        Assert.Equal(["tablica"], Names(result.GetProperty("missing")));
        Assert.Equal(["Tablica", "suvisno"], Names(result.GetProperty("unusedValues")));
    }

    [Fact]
    public async Task A_value_that_looks_like_a_placeholder_is_not_filled_again()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Upit", "{{a}} i {{b}}");
        var tools = new RenderDocumentTools(env.Context);

        var result = Parse(await tools.RenderDocument("upit.md", new() { ["a"] = "{{b}}", ["b"] = "B" }));

        Assert.Equal("{{b}} i B", result.GetProperty("text").GetString());
    }

    [Fact]
    public async Task A_document_without_placeholders_comes_back_unchanged()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Obican", "samo tekst");
        var tools = new RenderDocumentTools(env.Context);

        var result = Parse(await tools.RenderDocument("obican.md"));

        Assert.True(result.GetProperty("complete").GetBoolean());
        Assert.Equal("samo tekst", result.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Refuses_unsafe_paths_and_a_disabled_server()
    {
        using var env = new McpTestEnvironment();
        var tools = new RenderDocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.RenderDocument("../other/x.md"));
        await Assert.ThrowsAsync<McpException>(() => tools.RenderDocument("other/Posao/a3f9c2e1.bin"));
        await Assert.ThrowsAsync<McpException>(() => tools.RenderDocument(@"C:\Windows\win.ini"));
        await Assert.ThrowsAsync<McpException>(() => tools.RenderDocument("nema.md"));

        env.WriteWorkspace(s => s.McpEnabled = false);
        var ex = await Assert.ThrowsAsync<McpException>(() => tools.RenderDocument("upit.md"));
        Assert.Contains("disabled", ex.Message);
    }

    [Fact]
    public async Task Refuses_too_many_or_too_long_values()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Upit", "{{a}}");
        var tools = new RenderDocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.RenderDocument("upit.md", new() { ["a"] = new string('x', 10_001) }));
        var many = Enumerable.Range(0, 101).ToDictionary(i => "v" + i, _ => "x");
        await Assert.ThrowsAsync<McpException>(() => tools.RenderDocument("upit.md", many));
    }

    [Fact]
    public async Task The_server_does_not_touch_the_remembered_values_of_the_app()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Upit", "{{a}}");
        var remembered = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sniplake", "placeholder-values.json");
        var before = File.Exists(remembered) ? File.GetLastWriteTimeUtc(remembered) : (DateTime?)null;

        await new RenderDocumentTools(env.Context).RenderDocument("upit.md", new() { ["a"] = "tajna-vrijednost-testa" });

        var after = File.Exists(remembered) ? File.GetLastWriteTimeUtc(remembered) : (DateTime?)null;
        Assert.Equal(before, after);
        if (File.Exists(remembered))
        {
            Assert.DoesNotContain("tajna-vrijednost-testa", File.ReadAllText(remembered));
        }
    }
}
