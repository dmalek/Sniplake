using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

/// <summary>Projects for the assistant: only names without a focus, the documents of one project with it, and the lock.</summary>
public class ProjectFocusTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static McpTestEnvironment NewEnvironment(bool allowCreate = false, bool allowEdit = false, string locked = "")
    {
        var env = new McpTestEnvironment(focusedProject: "");
        env.WriteWorkspace(s =>
        {
            s.McpAllowCreate = allowCreate;
            s.McpAllowEdit = allowEdit;
            s.McpFocusedProject = locked;
        });
        return env;
    }

    private static DocumentRepository ProjectRepository(McpTestEnvironment env) =>
        new(FolderPathResolver.ForProjects(env.Paths), new DocumentSerializer());

    private static async Task<Document> AddDocumentAsync(
        McpTestEnvironment env, string project, string folder, string title, string content, params string[] tags)
    {
        var document = new Document { FolderPath = folder.Length == 0 ? project : project + "/" + folder, Title = title, Content = content, Tags = [.. tags] };
        await ProjectRepository(env).SaveAsync(document);
        return document;
    }

    private static List<string?> Titles(JsonElement results) =>
        results.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("title").GetString()).ToList();

    // ---- Without a focus -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Without_focus_only_the_names_of_the_projects_are_listed()
    {
        using var env = NewEnvironment();
        await AddDocumentAsync(env, "CRM", "Plans", "Plan uvođenja", "tajni plan");
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "DemoShop"));

        var workspace = Parse(await new WorkspaceTools(env.Context).GetWorkspace());

        Assert.Equal(["CRM", "DemoShop"], workspace.GetProperty("projects").EnumerateArray().Select(p => p.GetString()).ToList());
        Assert.Equal("free", workspace.GetProperty("focus").GetProperty("mode").GetString());
        Assert.False(workspace.GetProperty("focus").TryGetProperty("project", out _));
        Assert.DoesNotContain("tajni plan", workspace.GetRawText());
    }

    [Fact]
    public async Task Searches_return_only_the_documents_of_the_focused_project()
    {
        using var env = NewEnvironment();
        await AddDocumentAsync(env, "Other", "", "Duplikati upit", "select 1");
        await AddDocumentAsync(env, "CRM", "", "Duplikati analiza", "tekst");
        await new ProjectFocusTools(env.Context).FocusProject("CRM");

        var results = Parse(await new DocumentTools(env.Context).SearchDocuments("duplikati"));

        Assert.Equal(["Duplikati analiza"], Titles(results));
    }

    [Fact]
    public async Task Project_area_without_focus_asks_for_a_project()
    {
        using var env = NewEnvironment();
        await AddDocumentAsync(env, "CRM", "", "Analiza", "tekst");

        var error = await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).SearchDocuments("analiza"));

        Assert.Contains("CRM", error.Message);
        Assert.Contains("focus_project", error.Message);
    }

    // ---- The assistant chooses ---------------------------------------------------------------------------------------

    [Fact]
    public async Task The_assistant_can_focus_a_project_and_read_its_documents()
    {
        using var env = NewEnvironment();
        await AddDocumentAsync(env, "CRM", "Plans", "Plan uvođenja", "faza jedan");
        await AddDocumentAsync(env, "Other", "", "Tuđi dokument", "ne smije se vidjeti");

        var focus = Parse(await new ProjectFocusTools(env.Context).FocusProject("crm"));
        Assert.Equal("CRM", focus.GetProperty("project").GetString());

        var found = Parse(await new DocumentTools(env.Context).SearchDocuments());
        Assert.Equal(["Plan uvođenja"], Titles(found));
        var hit = found.GetProperty("results")[0];
        Assert.Equal("Plans/plan-uvodjenja.md", hit.GetProperty("path").GetString());

        var document = Parse(await new DocumentTools(env.Context).GetDocument("Plans/plan-uvodjenja.md"));
        Assert.Equal("faza jedan", document.GetProperty("content").GetString()!.Trim());
        Assert.Equal("CRM", document.GetProperty("project").GetString());
    }

    [Fact]
    public async Task A_focused_project_cannot_reach_other_projects_by_path()
    {
        using var env = NewEnvironment();
        await AddDocumentAsync(env, "CRM", "", "Moj", "a");
        await AddDocumentAsync(env, "Other", "", "Tuđi", "b");
        await env.AddDocumentAsync("SQL", "Other", "c");
        await new ProjectFocusTools(env.Context).FocusProject("CRM");

        await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).GetDocument("../Other/tudi.md"));
        await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).GetDocument("Other/tudi.md"));
        await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).GetDocument("../../Other/SQL/other.md"));
    }

    [Fact]
    public async Task Folder_filter_is_relative_to_the_focused_project_and_includes_subfolders()
    {
        using var env = NewEnvironment();
        await AddDocumentAsync(env, "CRM", "Work", "Dokument u Work", "tekst");
        await AddDocumentAsync(env, "CRM", "Work/Sub", "Dokument u Work/Sub", "tekst");
        await AddDocumentAsync(env, "Other", "Work", "Tuđi dokument u Work", "tekst");
        await new ProjectFocusTools(env.Context).FocusProject("CRM");
        var tools = new DocumentTools(env.Context);

        Assert.Equivalent(
            new[] { "Dokument u Work", "Dokument u Work/Sub" },
            Titles(Parse(await tools.SearchDocuments(folder: "Work"))));
        Assert.Equal(["Dokument u Work/Sub"], Titles(Parse(await tools.SearchDocuments(folder: "Work/Sub"))));
    }

    [Fact]
    public async Task Focusing_an_unknown_project_is_refused_and_lists_the_projects()
    {
        using var env = NewEnvironment();
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM"));

        var error = await Assert.ThrowsAsync<McpException>(() => new ProjectFocusTools(env.Context).FocusProject("Nope"));

        Assert.Contains("CRM", error.Message);
    }

    [Fact]
    public async Task Create_makes_a_new_project_only_when_creating_is_allowed()
    {
        using var refused = NewEnvironment(allowCreate: false);
        await Assert.ThrowsAsync<McpException>(() => new ProjectFocusTools(refused.Context).FocusProject("Novi", create: true));
        Assert.False(Directory.Exists(Path.Combine(refused.Root, "projects", "Novi")));

        using var allowed = NewEnvironment(allowCreate: true);
        var result = Parse(await new ProjectFocusTools(allowed.Context).FocusProject("Novi", create: true));

        Assert.Equal("Novi", result.GetProperty("project").GetString());
        Assert.True(Directory.Exists(Path.Combine(allowed.Root, "projects", "Novi")));
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a/b")]
    [InlineData(".hidden")]
    [InlineData("C:\\x")]
    public async Task A_project_name_is_one_plain_folder_name(string name)
    {
        using var env = NewEnvironment(allowCreate: true);

        await Assert.ThrowsAsync<McpException>(() => new ProjectFocusTools(env.Context).FocusProject(name, create: true));
    }

    // ---- Writing -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_document_is_created_in_the_focused_project_with_the_tag()
    {
        using var env = NewEnvironment(allowCreate: true);
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM", "Analyses"));
        await new ProjectFocusTools(env.Context).FocusProject("CRM");

        var result = Parse(await new CreateDocumentTools(env.Context).CreateDocument(
            "Analiza tablica", "nalaz", folder: "Analyses"));

        Assert.Equal("Analyses/analiza-tablica.md", result.GetProperty("path").GetString());
        var file = Path.Combine(env.Root, "projects", "CRM", "Analyses", "analiza-tablica.md");
        Assert.True(File.Exists(file));
        Assert.Contains("mcp", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task Without_a_focus_nothing_is_created_and_the_assistant_is_asked_to_choose_a_project()
    {
        using var env = NewEnvironment(allowCreate: true);
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM", "SQL"));

        var error = await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "select 1", folder: "SQL"));
        await Assert.ThrowsAsync<McpException>(() => new CreateFolderTools(env.Context).CreateFolder("Nova"));

        Assert.Contains("focus_project", error.Message);
        Assert.Empty(Directory.GetFiles(Path.Combine(env.Root, "projects", "CRM"), "*.md", SearchOption.AllDirectories));
        Assert.False(Directory.Exists(Path.Combine(env.Root, "projects", "CRM", "Nova")));
    }

    [Fact]
    public async Task A_project_document_can_be_changed_only_with_the_tag_and_a_copy_is_kept()
    {
        using var env = NewEnvironment(allowEdit: true);
        await AddDocumentAsync(env, "CRM", "", "Svoj", "tuđi tekst");
        var own = await AddDocumentAsync(env, "CRM", "", "Označen", "stari tekst", "mcp");
        await new ProjectFocusTools(env.Context).FocusProject("CRM");

        await Assert.ThrowsAsync<McpException>(() => new UpdateDocumentTools(env.Context).UpdateDocument(
            "svoj.md", append: "dodatak"));

        var version = Parse(await new DocumentTools(env.Context).GetDocument("oznacen.md"))
            .GetProperty("version").GetString();
        var result = Parse(await new UpdateDocumentTools(env.Context).UpdateDocument(
            "oznacen.md", version: version, content: "novi tekst"));

        Assert.True(result.GetProperty("updated").GetBoolean());
        var saved = await ProjectRepository(env).LoadAsync("CRM/oznacen.md");
        Assert.Equal("novi tekst", saved!.Content.Trim());
        var copies = Directory.GetFiles(
            Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "mcp-backups"), "*.md", SearchOption.AllDirectories);
        Assert.Single(copies);
        _ = own;
    }

    [Fact]
    public async Task Folders_are_created_inside_the_focused_project_only()
    {
        using var env = NewEnvironment(allowCreate: true);
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM"));
        await new ProjectFocusTools(env.Context).FocusProject("CRM");

        await new CreateFolderTools(env.Context).CreateFolder("Decisions");

        Assert.True(Directory.Exists(Path.Combine(env.Root, "projects", "CRM", "Decisions")));
        await Assert.ThrowsAsync<McpException>(
            () => new CreateFolderTools(env.Context).CreateFolder("../Other"));
    }

    // ---- Locked focus --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_locked_focus_gives_the_project_and_cannot_be_changed()
    {
        using var env = NewEnvironment(locked: "CRM");
        await AddDocumentAsync(env, "CRM", "", "Moj", "a");
        await AddDocumentAsync(env, "Other", "", "Tuđi", "b");

        var found = Parse(await new DocumentTools(env.Context).SearchDocuments());
        Assert.Equal(["Moj"], Titles(found));

        var error = await Assert.ThrowsAsync<McpException>(() => new ProjectFocusTools(env.Context).FocusProject("Other"));
        Assert.Contains("locked", error.Message);
        await Assert.ThrowsAsync<McpException>(() => new ProjectFocusTools(env.Context).FocusProject(null));

        var workspace = Parse(await new WorkspaceTools(env.Context).GetWorkspace());
        Assert.Equal("locked", workspace.GetProperty("focus").GetProperty("mode").GetString());
        Assert.Equal("CRM", workspace.GetProperty("focus").GetProperty("project").GetString());
    }

    [Fact]
    public async Task Locking_in_sniplake_takes_over_from_what_the_assistant_chose()
    {
        using var env = NewEnvironment();
        await AddDocumentAsync(env, "CRM", "", "Moj", "a");
        await AddDocumentAsync(env, "Other", "", "Tuđi", "b");
        await new ProjectFocusTools(env.Context).FocusProject("Other");

        env.WriteWorkspace(s => s.McpFocusedProject = "CRM");

        Assert.Equal(["Moj"], Titles(Parse(await new DocumentTools(env.Context).SearchDocuments())));
    }

    [Fact]
    public async Task When_the_locked_project_is_gone_the_focus_stays_locked_and_no_project_is_available()
    {
        using var env = NewEnvironment(locked: "CRM", allowCreate: true);
        await AddDocumentAsync(env, "Other", "", "Tuđi", "b");
        await env.AddDocumentAsync("SQL", "Upit", "select 1");

        var error = await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).SearchDocuments());
        Assert.Contains("no longer exists", error.Message);
        Assert.Contains("Sniplake", error.Message);

        // The assistant cannot slip into another project, and cannot create one to get out of the lock.
        await Assert.ThrowsAsync<McpException>(() => new ProjectFocusTools(env.Context).FocusProject("Other"));
        await Assert.ThrowsAsync<McpException>(() => new ProjectFocusTools(env.Context).FocusProject("CRM", create: true));
        Assert.False(Directory.Exists(Path.Combine(env.Root, "projects", "CRM")));

        var workspace = Parse(await new WorkspaceTools(env.Context).GetWorkspace());
        Assert.Equal("locked", workspace.GetProperty("focus").GetProperty("mode").GetString());
        Assert.Contains("no longer exists", workspace.GetProperty("focus").GetProperty("notice").GetString());

        // No document is available, but the templates keep working.
        await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).SearchDocuments());
        await new TemplateTools(env.Context).ListTemplates();
    }

    [Fact]
    public async Task When_the_chosen_project_is_gone_the_assistant_is_told_and_can_choose_again()
    {
        using var env = NewEnvironment();
        await AddDocumentAsync(env, "CRM", "", "Moj", "a");
        await AddDocumentAsync(env, "Other", "", "Drugi", "b");
        await new ProjectFocusTools(env.Context).FocusProject("CRM");

        Directory.Delete(Path.Combine(env.Root, "projects", "CRM"), recursive: true);

        var error = await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).SearchDocuments());
        Assert.Contains("no longer exists", error.Message);

        await new ProjectFocusTools(env.Context).FocusProject("Other");
        Assert.Equal(["Drugi"], Titles(Parse(await new DocumentTools(env.Context).SearchDocuments())));
    }

    // ---- Nothing leaks ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Answers_never_contain_the_folder_of_the_workspace()
    {
        using var env = NewEnvironment(allowCreate: true, locked: "CRM");
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM", "Plans"));
        await AddDocumentAsync(env, "CRM", "Plans", "Plan", "tekst");

        var answers = new[]
        {
            await new WorkspaceTools(env.Context).GetWorkspace(),
            await new DocumentTools(env.Context).SearchDocuments(),
            await new DocumentTools(env.Context).GetDocument("Plans/plan.md"),
            await new FolderTools(env.Context).ListFolders(),
            await new CreateDocumentTools(env.Context).CreateDocument("Novi", "x", folder: "Plans"),
        };

        foreach (var answer in answers)
        {
            Assert.DoesNotContain(env.Root, answer, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("settings.json", answer, StringComparison.OrdinalIgnoreCase);
        }
    }
}
