using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

/// <summary>The user narrowed the locked project focus to a folder or a document: nothing outside it is available.</summary>
public class ProjectScopeTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static async Task<McpTestEnvironment> NewEnvironmentAsync(string scope, bool allowCreate = false, bool allowEdit = false, string locked = "CRM", string? kind = null)
    {
        var env = new McpTestEnvironment(focusedProject: "");
        env.WriteWorkspace(s =>
        {
            s.McpAllowCreate = allowCreate;
            s.McpAllowEdit = allowEdit;
            s.McpFocusedProject = locked;
            s.McpFocusedScope = scope;
            s.McpFocusedScopeKind = kind ?? (scope.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? "document" : "folder");
        });

        var repository = new DocumentRepository(FolderPathResolver.ForProjects(env.Paths), new DocumentSerializer());
        foreach (var (folder, title) in new[] { ("CRM/Plans/Payment", "Platni plan"), ("CRM/Plans", "Opci plan"), ("CRM/Analyses", "Analiza") })
        {
            await repository.SaveAsync(new Document { FolderPath = folder, Title = title, Content = "tekst " + title, Tags = ["mcp"] });
        }
        return env;
    }

    private static List<string?> Titles(JsonElement results) =>
        results.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("title").GetString()).ToList();

    [Fact]
    public async Task Search_finds_only_documents_in_the_narrowed_folder_and_says_where()
    {
        using var env = await NewEnvironmentAsync("Plans/Payment");

        var found = Parse(await new DocumentTools(env.Context).SearchDocuments());

        Assert.Equal(["Platni plan"], Titles(found));
        Assert.Equal("Plans/Payment", found.GetProperty("scope").GetString());
        Assert.Contains("narrowed focus", found.GetProperty("scopeDocument").GetString());
    }

    [Fact]
    public async Task An_empty_search_says_it_is_empty_only_within_the_focus()
    {
        using var env = await NewEnvironmentAsync("Plans/Payment");

        var found = Parse(await new DocumentTools(env.Context).SearchDocuments("analiza"));

        Assert.Empty(Titles(found));
        var document = found.GetProperty("scopeDocument").GetString()!;
        Assert.Contains("Nothing found within the narrowed focus", document);
        Assert.Contains("duplicate", document);
    }

    [Fact]
    public async Task A_whole_project_focus_has_no_scope_in_the_answers()
    {
        using var env = await NewEnvironmentAsync("");

        var found = Parse(await new DocumentTools(env.Context).SearchDocuments());

        Assert.Equal(3, Titles(found).Count);
        Assert.False(found.TryGetProperty("scope", out _));
    }

    [Fact]
    public async Task A_scope_without_a_locked_project_is_ignored()
    {
        using var env = await NewEnvironmentAsync("Plans/Payment", locked: "");
        await new ProjectFocusTools(env.Context).FocusProject("CRM");

        var found = Parse(await new DocumentTools(env.Context).SearchDocuments());

        Assert.Equal(3, Titles(found).Count);
    }

    [Fact]
    public async Task A_document_outside_the_focus_is_refused_the_same_whether_it_exists_or_not()
    {
        using var env = await NewEnvironmentAsync("Plans/Payment");
        var tools = new DocumentTools(env.Context);

        var inside = Parse(await tools.GetDocument("Plans/Payment/platni-plan.md"));
        Assert.Equal("Platni plan", inside.GetProperty("title").GetString());

        var existing = await Assert.ThrowsAsync<McpException>(() => tools.GetDocument("Analyses/analiza.md"));
        var missing = await Assert.ThrowsAsync<McpException>(() => tools.GetDocument("Analyses/nema.md"));
        Assert.Equal(existing.Message, missing.Message);
        Assert.Contains("outside the narrowed focus (Plans/Payment)", existing.Message);

        // Inside the focus a missing document is an ordinary "not found".
        var absent = await Assert.ThrowsAsync<McpException>(() => tools.GetDocument("Plans/Payment/nema.md"));
        Assert.Contains("not found", absent.Message);
    }

    [Fact]
    public async Task The_folder_name_prefix_is_not_enough()
    {
        using var env = await NewEnvironmentAsync("Plans/Payment");
        await new DocumentRepository(FolderPathResolver.ForProjects(env.Paths), new DocumentSerializer())
            .SaveAsync(new Document { FolderPath = "CRM/Plans/Payment2", Title = "Susjed", Content = "x" });

        var found = Parse(await new DocumentTools(env.Context).SearchDocuments());

        Assert.Equal(["Platni plan"], Titles(found));
        await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).GetDocument("Plans/Payment2/susjed.md"));
    }

    [Fact]
    public async Task Update_and_render_outside_the_focus_are_refused()
    {
        using var env = await NewEnvironmentAsync("Plans/Payment", allowEdit: true);

        var update = await Assert.ThrowsAsync<McpException>(() =>
            new UpdateDocumentTools(env.Context).UpdateDocument("Analyses/analiza.md", append: "x"));
        Assert.Contains("narrowed focus", update.Message);
        var render = await Assert.ThrowsAsync<McpException>(() =>
            new RenderDocumentTools(env.Context).RenderDocument("Analyses/analiza.md"));
        Assert.Contains("narrowed focus", render.Message);
    }

    [Fact]
    public async Task List_folders_shows_the_narrowed_folder_and_below_but_not_the_top_level()
    {
        using var env = await NewEnvironmentAsync("Plans");
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM", "Plans", "Payment", "Deep"));

        var listed = Parse(await new FolderTools(env.Context).ListFolders());

        var paths = listed.GetProperty("folders").EnumerateArray().Select(f => f.GetProperty("path").GetString()).ToList();
        Assert.Equal(["Plans", "Plans/Payment", "Plans/Payment/Deep"], paths);
        Assert.Equal("Plans", listed.GetProperty("scope").GetString());
    }

    [Fact]
    public async Task Get_workspace_tells_the_scope_and_counts_only_what_is_inside()
    {
        using var env = await NewEnvironmentAsync("Plans");

        var focus = Parse(await new WorkspaceTools(env.Context).GetWorkspace()).GetProperty("focus");

        Assert.Equal("Plans", focus.GetProperty("scope").GetString());
        Assert.Equal("folder", focus.GetProperty("scopeKind").GetString());
        Assert.Equal(2, focus.GetProperty("documents").GetInt32());
        Assert.Contains("narrowed", focus.GetProperty("scopeDocument").GetString());
        Assert.DoesNotContain("Analyses", focus.GetProperty("folders").GetRawText());
    }

    [Fact]
    public async Task New_documents_default_to_the_narrowed_folder_but_can_be_created_elsewhere_in_the_project()
    {
        using var env = await NewEnvironmentAsync("Plans/Payment", allowCreate: true);
        var tools = new CreateDocumentTools(env.Context);

        var created = Parse(await tools.CreateDocument("Novi", "tekst"));
        Assert.Equal("Plans/Payment/novi.md", created.GetProperty("path").GetString());
        Assert.False(created.TryGetProperty("focusDocument", out _)); // inside the focus: nothing to add (null fields are left out)

        var elsewhere = Parse(await tools.CreateDocument("Drugi", "tekst", folder: "Analyses"));
        Assert.Equal("Analyses/drugi.md", elsewhere.GetProperty("path").GetString());
        var document = elsewhere.GetProperty("focusDocument").GetString()!; // outside the focus: the assistant is told to say where it is
        Assert.Contains("outside the narrowed focus", document);
        Assert.Contains("Analyses", document);
        Assert.Contains("tell the user", document);
        Assert.True(File.Exists(Path.Combine(env.Root, "projects", "CRM", "Analyses", "drugi.md")));
    }

    [Fact]
    public async Task Folders_can_be_created_inside_and_outside_the_narrowed_folder()
    {
        using var env = await NewEnvironmentAsync("Plans", allowCreate: true);
        var tools = new CreateFolderTools(env.Context);

        await tools.CreateFolder("Plans/Novo");
        Assert.True(Directory.Exists(Path.Combine(env.Root, "projects", "CRM", "Plans", "Novo")));

        await tools.CreateFolder("Analyses/Novo");
        Assert.True(Directory.Exists(Path.Combine(env.Root, "projects", "CRM", "Analyses", "Novo")));
    }

    [Fact]
    public async Task A_document_as_the_focus_allows_reading_only_that_document_but_new_ones_can_be_created()
    {
        using var env = await NewEnvironmentAsync("Plans/opci-plan.md", allowCreate: true);

        var found = Parse(await new DocumentTools(env.Context).SearchDocuments());
        Assert.Equal(["Opci plan"], Titles(found));

        Parse(await new DocumentTools(env.Context).GetDocument("Plans/opci-plan.md"));
        await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).GetDocument("Plans/Payment/platni-plan.md"));

        var create = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Novi", "tekst", folder: "Plans"));
        Assert.Equal("Plans/novi.md", create.GetProperty("path").GetString());
        await new CreateFolderTools(env.Context).CreateFolder("Plans/Novo");

        var folders = Parse(await new FolderTools(env.Context).ListFolders());
        Assert.Empty(folders.GetProperty("folders").EnumerateArray());
    }

    [Fact]
    public async Task The_assistant_cannot_change_the_scope_and_a_missing_folder_is_reported()
    {
        using var env = await NewEnvironmentAsync("Gone");

        var session = await env.Context.OpenAsync();
        Assert.NotNull(session.Focus.Scope);
        Assert.Contains("no longer exists", session.Focus.Notice);

        await Assert.ThrowsAsync<McpException>(() => new ProjectFocusTools(env.Context).FocusProject("CRM"));
        var found = Parse(await new DocumentTools(env.Context).SearchDocuments());
        Assert.Empty(Titles(found));
    }

    [Fact]
    public async Task An_invalid_scope_leaves_no_project_available()
    {
        using var env = await NewEnvironmentAsync("../Other");

        var session = await env.Context.OpenAsync();

        Assert.Null(session.Focus.Project);
        Assert.True(session.Focus.Locked);
        await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).SearchDocuments());
    }

    private static async Task<McpTestEnvironment> NewTopicEnvironmentAsync(string topic, string? kind)
    {
        var env = new McpTestEnvironment(focusedProject: "");
        env.WriteWorkspace(s =>
        {
            s.McpAllowCreate = true;
            s.McpFocusedProject = "CRM";
            s.McpFocusedScope = topic;
            s.McpFocusedScopeKind = kind ?? string.Empty;
        });

        var repository = new DocumentRepository(FolderPathResolver.ForProjects(env.Paths), new DocumentSerializer());
        foreach (var (folder, title) in new[]
                 {
                     ("CRM/Plans/Login", "Plan prijave"), ("CRM/Analyses/login", "Analiza prijave"),
                     ("CRM/Plans/Payment", "Plan placanja"), ("CRM/Plans", "Opci plan"),
                 })
        {
            await repository.SaveAsync(new Document { FolderPath = folder, Title = title, Content = "tekst " + title, Tags = ["mcp"] });
        }
        return env;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("topic")] // a topic focus of an older version: the topic is gone, so the whole project is available
    public async Task A_scope_without_a_known_kind_is_no_narrowing(string? kind)
    {
        using var env = await NewTopicEnvironmentAsync("Login", kind);

        var found = Parse(await new DocumentTools(env.Context).SearchDocuments());

        Assert.Equal(4, Titles(found).Count);
    }
}
