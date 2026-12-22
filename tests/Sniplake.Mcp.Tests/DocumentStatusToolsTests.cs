using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

/// <summary>The status of project documents for the assistant: read and search only (the assistant never sets it), never on files outside a project.</summary>
public class DocumentStatusToolsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static McpTestEnvironment NewEnvironment()
    {
        var env = new McpTestEnvironment(focusedProject: "");
        env.WriteWorkspace(s =>
        {
            s.McpAllowCreate = true;
            s.McpAllowEdit = true;
        });
        return env;
    }

    private static DocumentRepository ProjectRepository(McpTestEnvironment env) =>
        new(FolderPathResolver.ForProjects(env.Paths), new DocumentSerializer());

    private static async Task<Document> AddAsync(
        McpTestEnvironment env, string title, DocumentStatus status, HandOff? handOff = null, params string[] tags)
    {
        var document = new Document { FolderPath = "CRM", Title = title, Content = "tekst", Tags = [.. tags] };
        DocumentStatusField.Set(document, status, handOff);
        await ProjectRepository(env).SaveAsync(document);
        return document;
    }

    private static async Task<DocumentTools> FocusedAsync(McpTestEnvironment env)
    {
        await new ProjectFocusTools(env.Context).FocusProject("CRM");
        return new DocumentTools(env.Context);
    }

    private static List<string?> Titles(JsonElement results) =>
        results.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("title").GetString()).Order().ToList();

    [Fact]
    public async Task Reading_a_document_gives_its_status_and_its_hand_off()
    {
        using var env = NewEnvironment();
        var document = await AddAsync(env, "Plan", DocumentStatus.Out, new HandOff("Review", "repo/docs/plan.md", true));
        var tools = await FocusedAsync(env);

        var read = Parse(await tools.GetDocument(document.FileName!));

        Assert.Equal("out", read.GetProperty("status").GetString());
        var handOff = read.GetProperty("handOff");
        Assert.Equal("Review", handOff.GetProperty("for").GetString());
        Assert.Equal("repo/docs/plan.md", handOff.GetProperty("to").GetString());
        Assert.True(handOff.GetProperty("expectReturn").GetBoolean());
        Assert.False(read.TryGetProperty("fields", out _));
    }

    [Fact]
    public async Task A_document_without_the_field_reads_as_a_draft()
    {
        using var env = NewEnvironment();
        var document = await AddAsync(env, "Plan", DocumentStatus.Draft);
        var tools = await FocusedAsync(env);

        var read = Parse(await tools.GetDocument(document.FileName!));

        Assert.Equal("draft", read.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Search_leaves_out_closed_documents_unless_they_are_asked_for()
    {
        using var env = NewEnvironment();
        await AddAsync(env, "Radni", DocumentStatus.Editing);
        await AddAsync(env, "Gotov", DocumentStatus.Done);
        await AddAsync(env, "Preseljen", DocumentStatus.Out, new HandOff(null, "repo", false));
        await AddAsync(env, "Cekam", DocumentStatus.Out, new HandOff("Review", "Marko", true));
        await AddAsync(env, "Odbačen", DocumentStatus.Obsolete);
        var tools = await FocusedAsync(env);

        var obsoleteAsked = Parse(await tools.SearchDocuments(status: ["obsolete"]));
        Assert.Equal(["Odbačen"], Titles(obsoleteAsked));

        var normal = Parse(await tools.SearchDocuments());
        Assert.Equal(["Cekam", "Gotov", "Radni"], Titles(normal));

        var asked = Parse(await tools.SearchDocuments(status: ["out"]));
        Assert.Equal(["Cekam", "Preseljen"], Titles(asked));
        var gone = asked.GetProperty("results").EnumerateArray().Single(r => r.GetProperty("title").GetString() == "Preseljen");
        Assert.Equal("repo", gone.GetProperty("handOff").GetProperty("to").GetString());
        Assert.False(gone.GetProperty("handOff").GetProperty("expectReturn").GetBoolean());

        var several = Parse(await tools.SearchDocuments(status: ["editing", "out"]));
        Assert.Equal(["Cekam", "Preseljen", "Radni"], Titles(several));
    }

    [Fact]
    public async Task An_unknown_status_in_a_search_is_refused()
    {
        using var env = NewEnvironment();
        await AddAsync(env, "Plan", DocumentStatus.Draft);
        var tools = await FocusedAsync(env);

        await Assert.ThrowsAsync<McpException>(() => tools.SearchDocuments(status: ["finished"]));
    }

    [Fact]
    public async Task Editing_an_editing_document_keeps_it_editing_and_a_draft_becomes_editing()
    {
        using var env = NewEnvironment();
        var working = await AddAsync(env, "Moj", DocumentStatus.Editing, null, "mcp");
        var draft = await AddAsync(env, "Nacrt", DocumentStatus.Draft, null, "mcp");
        var tagged = await AddAsync(env, "Samo tag", DocumentStatus.Draft, null, "mcp");
        await FocusedAsync(env);
        var update = new UpdateDocumentTools(env.Context);

        var result = Parse(await update.UpdateDocument(working.FileName!, append: "još teksta"));
        await update.UpdateDocument(draft.FileName!, append: "još teksta");
        await update.UpdateDocument(tagged.FileName!, tags: ["novi"]);

        Assert.Equal("editing", result.GetProperty("status").GetString());
        Assert.Equal(DocumentStatus.Editing, DocumentStatusField.Get((await ProjectRepository(env).LoadAsync(working.RelativePath!))!));
        Assert.Equal(DocumentStatus.Editing, DocumentStatusField.Get((await ProjectRepository(env).LoadAsync(draft.RelativePath!))!));
        Assert.Equal(DocumentStatus.Draft, DocumentStatusField.Get((await ProjectRepository(env).LoadAsync(tagged.RelativePath!))!)); // no text change
    }

    [Theory]
    [InlineData(DocumentStatus.Done)]
    [InlineData(DocumentStatus.Out)]
    [InlineData(DocumentStatus.Obsolete)]
    public async Task A_closed_document_cannot_be_changed(DocumentStatus status)
    {
        using var env = NewEnvironment();
        var closed = await AddAsync(env, "Zatvoren", status, status == DocumentStatus.Out ? new HandOff("Review", "Marko", true) : null, "mcp");
        await FocusedAsync(env);
        var update = new UpdateDocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => update.UpdateDocument(closed.FileName!, append: "x"));
        await Assert.ThrowsAsync<McpException>(() => update.UpdateDocument(closed.FileName!, tags: ["novi"]));

        var saved = (await ProjectRepository(env).LoadAsync(closed.RelativePath!))!;
        Assert.Equal(status, DocumentStatusField.Get(saved));
        Assert.DoesNotContain("x", saved.Content.Split('\n'));
    }

    [Fact]
    public async Task A_new_project_document_always_starts_as_draft()
    {
        using var env = NewEnvironment();
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM", "Plans"));
        await FocusedAsync(env);

        var plain = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Prvi", "x", folder: "Plans"));

        Assert.Equal("draft", plain.GetProperty("status").GetString());
        var saved = (await ProjectRepository(env).LoadAsync("CRM/" + plain.GetProperty("path").GetString()!))!;
        Assert.Equal(DocumentStatus.Draft, DocumentStatusField.Get(saved));
    }

    [Fact]
    public void The_tools_have_no_status_parameter()
    {
        Assert.DoesNotContain(typeof(CreateDocumentTools).GetMethod(nameof(CreateDocumentTools.CreateDocument))!.GetParameters(), p => p.Name == "status");
        Assert.DoesNotContain(typeof(UpdateDocumentTools).GetMethod(nameof(UpdateDocumentTools.UpdateDocument))!.GetParameters(), p => p.Name == "status");
    }

    [Fact]
    public void The_instructions_explain_the_statuses()
    {
        var text = McpInstructions.Build("Default");

        Assert.Contains("out (handed off", text);
        Assert.Contains("obsolete", text);
        Assert.Contains("expectReturn=true", text);
        Assert.Contains("only the user does, in Sniplake", text);
    }
}
