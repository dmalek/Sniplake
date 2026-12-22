using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

/// <summary>The kind of a project document for the assistant: a fixed English key, stored in the document itself, never given by a folder.</summary>
public class DocumentKindToolsTests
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

    // The project's kinds; the folders are ordinary ones, named as the user likes, and play no part in a kind.
    private static async Task<ProjectKindService> KindsAsync(McpTestEnvironment env, params DocumentKind[] kinds)
    {
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM"));
        var info = new ProjectInfoService(env.Paths);
        await info.SetAsync("CRM", new ProjectInfo("CRM"));
        var service = new ProjectKindService(env.Paths, info);
        foreach (var kind in kinds)
        {
            await service.EnableAsync("CRM", kind);
        }
        foreach (var folder in new[] { "Planovi", "Analize", "Sazetci", "Ostalo" })
        {
            Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM", folder));
        }
        return service;
    }

    private static async Task FocusAsync(McpTestEnvironment env) =>
        await new ProjectFocusTools(env.Context).FocusProject("CRM");

    private static DocumentRepository ProjectRepository(McpTestEnvironment env) =>
        new(FolderPathResolver.ForProjects(env.Paths), new DocumentSerializer());

    [Fact]
    public async Task The_workspace_lists_the_kinds_and_the_folders_carry_no_kind()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Plan, DocumentKind.Analysis);
        await FocusAsync(env);

        var workspace = Parse(await new WorkspaceTools(env.Context).GetWorkspace());
        var focus = workspace.GetProperty("focus");
        Assert.Equal(["analysis", "plan"], focus.GetProperty("kinds").EnumerateArray().Select(k => k.GetProperty("key").GetString()).Order().ToList());
        Assert.All(focus.GetProperty("kinds").EnumerateArray(), k => Assert.False(k.TryGetProperty("folder", out _)));
        Assert.All(focus.GetProperty("folders").EnumerateArray(), f => Assert.False(f.TryGetProperty("kind", out _)));

        var folders = Parse(await new FolderTools(env.Context).ListFolders());
        Assert.All(folders.GetProperty("folders").EnumerateArray(), f => Assert.False(f.TryGetProperty("kind", out _)));
    }

    [Fact]
    public async Task Create_with_a_kind_writes_it_into_the_document_and_uses_the_kind_template()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Plan);
        await FocusAsync(env);

        // The folder is the one named.
        var created = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Dodaj izvoz", "Opis taska", folder: "Ostalo", kind: "plan", complete: false));

        Assert.Equal("Ostalo", created.GetProperty("folder").GetString());
        Assert.Equal("plan", created.GetProperty("kind").GetString());
        Assert.Equal("Plan", created.GetProperty("template").GetString());
        var saved = (await ProjectRepository(env).LoadAsync("CRM/" + created.GetProperty("path").GetString()!))!;
        Assert.Equal(DocumentKind.Plan, DocumentKindField.Get(saved));
        Assert.Contains("## Steps", saved.Content);
        Assert.Contains("Opis taska", saved.Content);
    }

    [Fact]
    public async Task Create_from_a_structured_template_without_complete_is_refused_and_saves_nothing()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Summary);
        await FocusAsync(env);
        // A user's template of the kind: only headings, no {{content}} place.
        File.WriteAllText(Path.Combine(env.Root, "templates", "summary.md"),
            "---\n_name: Summary\n_title: \"{{title}}\"\n---\n\n## Što je napravljeno\n\n## Odstupanja od plana\n\n## Odluke\n\n## Otvoreno\n");
        var create = new CreateDocumentTools(env.Context);

        var ex = await Assert.ThrowsAsync<ModelContextProtocol.McpException>(
            () => create.CreateDocument("Sazetak", "## Što je napravljeno\n\nTekst", folder: "Sazetci", kind: "summary"));

        Assert.Contains("complete=true", ex.Message);
        Assert.Empty(Directory.EnumerateFiles(env.Root, "sazetak*.md", SearchOption.AllDirectories));

        var created = Parse(await create.CreateDocument("Sazetak", "## Što je napravljeno\n\nTekst", folder: "Sazetci", kind: "summary", complete: true));
        var saved = (await ProjectRepository(env).LoadAsync("CRM/" + created.GetProperty("path").GetString()!))!;
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(saved.Content, "## Što je napravljeno"));
    }

    [Fact]
    public async Task Get_template_gives_the_kind_template_as_structured_and_complete_saves_the_text_as_the_body()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Plan);
        await FocusAsync(env);
        var create = new CreateDocumentTools(env.Context);

        var template = Parse(await create.GetTemplate(folder: "Planovi", kind: "plan"));
        Assert.True(template.GetProperty("structured").GetBoolean());
        Assert.Contains("## Steps", template.GetProperty("content").GetString());

        var body = "## Goal\n\nCilj\n\n## Steps\n\n- [ ] Prvi\n\n## Open questions\n\nJe li ok?";
        var created = Parse(await create.CreateDocument("Plan C", body, folder: "Planovi", kind: "plan", complete: true));

        var saved = (await ProjectRepository(env).LoadAsync("CRM/" + created.GetProperty("path").GetString()!))!;
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(saved.Content, "## Goal"));
        Assert.Contains("- [ ] Prvi", saved.Content);
        Assert.DoesNotContain("- [ ] \n", saved.Content);
    }

    [Fact]
    public async Task Get_template_without_a_folder_works_with_no_project_in_focus()
    {
        using var env = NewEnvironment();
        var create = new CreateDocumentTools(env.Context);

        var def = Parse(await create.GetTemplate());
        Assert.Contains("{{content}}", def.GetProperty("content").GetString());

        var named = Parse(await create.GetTemplate(template: "Default"));
        Assert.False(named.GetProperty("structured").GetBoolean());

        await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => create.GetTemplate(folder: "Planovi"));
    }

    [Fact]
    public void Only_a_body_of_just_content_is_simple()
    {
        static bool Structured(string body) => new DocumentTemplate { FileName = "t.md", Name = "t", Content = body }.IsStructured();

        Assert.False(Structured("{{content}}"));
        Assert.False(Structured("\n\n  {{content}} \n\n"));
        Assert.True(Structured("```sql\n{{content}}\n```"));
        Assert.True(Structured("## Goal\n\n{{content}}"));
        Assert.True(Structured("{{date}}\n\n{{content}}"));
        Assert.True(Structured("- [ ] stavka"));
    }

    [Fact]
    public async Task A_kind_can_be_given_with_any_folder()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Plan);
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM", "Planovi", "Sprint 1"));
        await FocusAsync(env);
        var create = new CreateDocumentTools(env.Context);

        var inside = Parse(await create.CreateDocument("Prvi", "x", folder: "Planovi/Sprint 1", kind: "plan", complete: true));
        Assert.Equal("plan", inside.GetProperty("kind").GetString());
        var elsewhere = Parse(await create.CreateDocument("Drugi", "x", folder: "Ostalo", kind: "plan", complete: true));
        Assert.Equal("plan", elsewhere.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task A_document_cannot_be_created_directly_in_the_project_folder()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Plan);
        await FocusAsync(env);

        var ex = await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Bez mape", "x"));
        Assert.Contains("folder", ex.Message);
        Assert.Empty(Directory.GetFiles(Path.Combine(env.Root, "projects", "CRM"), "*.md"));
    }

    [Fact]
    public async Task A_kind_the_project_does_not_use_or_that_does_not_exist_is_refused()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Plan);
        await FocusAsync(env);
        var create = new CreateDocumentTools(env.Context);

        var notUsed = await Assert.ThrowsAsync<McpException>(() => create.CreateDocument("A", "x", folder: "Ostalo", kind: "analysis"));
        // The refusal says which kinds this project does have, with their purpose.
        Assert.Contains("plan (" + DocumentKinds.Purpose(DocumentKind.Plan), notUsed.Message);
        await Assert.ThrowsAsync<McpException>(() => create.CreateDocument("B", "x", folder: "Ostalo", kind: "Planovi"));
    }

    [Fact]
    public async Task Kind_and_status_filters_leave_out_documents_without_a_kind()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Plan, DocumentKind.Analysis);
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM", "SQL"));
        await FocusAsync(env);
        var create = new CreateDocumentTools(env.Context);
        await create.CreateDocument("Snip", "x", folder: "SQL");
        await create.CreateDocument("Plan A", "x", folder: "Planovi", kind: "plan", complete: true);
        await create.CreateDocument("Analiza A", "x", folder: "Analize", kind: "analysis", complete: true);
        var tools = new DocumentTools(env.Context);

        static List<string?> Titles(JsonElement r) => r.GetProperty("results").EnumerateArray().Select(x => x.GetProperty("title").GetString()).ToList();

        // A document without a kind never matches a kind filter.
        var all = Parse(await tools.SearchDocuments(kind: "plan"));
        Assert.Equal(["Plan A"], Titles(all));
        Assert.Equal(["Analiza A", "Plan A", "Snip"], Titles(Parse(await tools.SearchDocuments(status: ["draft"]))).OrderBy(t => t).ToList());
        Assert.Equal(["Analiza A", "Plan A", "Snip"], Titles(Parse(await tools.SearchDocuments())).OrderBy(t => t).ToList());

        // The result says what the search covered.
        Assert.StartsWith("Only the documents of the focused project", all.GetProperty("searched").GetProperty("coverage").GetString());
    }

    [Fact]
    public async Task Reading_and_searching_give_the_kind_and_search_can_filter_by_it()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Plan, DocumentKind.Analysis);
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "CRM", "Bilješke"));
        await FocusAsync(env);
        var create = new CreateDocumentTools(env.Context);
        var plan = Parse(await create.CreateDocument("Plan A", "tekst", folder: "Planovi", kind: "plan", complete: true));
        await create.CreateDocument("Analiza A", "tekst", folder: "Analize", kind: "analysis", complete: true);
        await create.CreateDocument("Obična", "tekst", folder: "Bilješke");
        var tools = new DocumentTools(env.Context);

        var read = Parse(await tools.GetDocument(plan.GetProperty("path").GetString()!));
        Assert.Equal("plan", read.GetProperty("kind").GetString());

        var all = Parse(await tools.SearchDocuments());
        Assert.Equal(3, all.GetProperty("total").GetInt32());
        var plain = all.GetProperty("results").EnumerateArray().Single(r => r.GetProperty("title").GetString() == "Obična");
        Assert.False(plain.TryGetProperty("kind", out _));

        var onlyPlans = Parse(await tools.SearchDocuments(kind: "plan"));
        Assert.Equal(["Plan A"], onlyPlans.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("title").GetString()).ToList());

        await Assert.ThrowsAsync<McpException>(() => tools.SearchDocuments(kind: "task"));
    }

    [Fact]
    public void The_instructions_explain_the_kinds()
    {
        var text = McpInstructions.Build("Default");

        // The kinds are the project's own: the instructions point to get_workspace and list none of them.
        Assert.Contains("focus.kinds", text);
        foreach (var kind in DocumentKinds.Ordered)
        {
            Assert.DoesNotContain($"- {DocumentKinds.Key(kind)}: ", text);
        }
        Assert.Contains("give kind and a folder to create_document", text);
    }

    [Fact]
    public async Task The_workspace_lists_only_the_kinds_the_project_uses_even_when_the_focus_is_narrowed()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Plan, DocumentKind.Analysis);
        await FocusAsync(env);

        var workspace = Parse(await new WorkspaceTools(env.Context).GetWorkspace());
        var kinds = workspace.GetProperty("focus").GetProperty("kinds").EnumerateArray().ToList();

        Assert.Equal(["analysis", "plan"], kinds.Select(k => k.GetProperty("key").GetString()).Order().ToList());
        var plan = kinds.Single(k => k.GetProperty("key").GetString() == "plan");
        Assert.Equal(DocumentKinds.Purpose(DocumentKind.Plan), plan.GetProperty("purpose").GetString());
        Assert.DoesNotContain(kinds, k => k.GetProperty("key").GetString() == "decision");
    }

    [Fact]
    public async Task The_purpose_of_a_kind_is_the_projects_own_when_it_has_one()
    {
        using var env = NewEnvironment();
        await KindsAsync(env, DocumentKind.Plan, DocumentKind.Analysis);
        var folder = Path.Combine(env.Root, "projects", "CRM");
        var current = await ProjectInfoFile.ReadAsync(folder);
        var settings = new Dictionary<string, ProjectKindSetting>(current!.Kinds!)
        {
            ["plan"] = current.Kinds!["plan"] with { Purpose = "Quarterly roadmap for the sales team" },
        };
        await ProjectInfoFile.WriteAsync(folder, current with { Kinds = settings });
        await FocusAsync(env);

        var workspace = Parse(await new WorkspaceTools(env.Context).GetWorkspace());
        var kinds = workspace.GetProperty("focus").GetProperty("kinds").EnumerateArray().ToList();
        Assert.Equal("Quarterly roadmap for the sales team", kinds.Single(k => k.GetProperty("key").GetString() == "plan").GetProperty("purpose").GetString());
        // A kind without its own purpose keeps the default.
        Assert.Equal(DocumentKinds.Purpose(DocumentKind.Analysis), kinds.Single(k => k.GetProperty("key").GetString() == "analysis").GetProperty("purpose").GetString());

    }

    [Fact]
    public async Task A_kind_can_be_given_by_its_label_and_an_unknown_one_lists_the_project_kinds()
    {
        using var env = NewEnvironment();
        var kinds = await KindsAsync(env, DocumentKind.Plan);
        var info = await new ProjectInfoService(env.Paths).GetAsync("CRM");
        var settings = new Dictionary<string, ProjectKindSetting>(info.Kinds!) { ["plan"] = info.Kinds!["plan"] with { Label = "Planovi" } };
        await ProjectInfoFile.WriteAsync(Path.Combine(env.Root, "projects", "CRM"), info with { Kinds = settings });
        await FocusAsync(env);

        var tools = new DocumentTools(env.Context);
        // The label works like the key.
        await tools.SearchDocuments(kind: "planovi");

        var error = await Assert.ThrowsAsync<McpException>(() => tools.SearchDocuments(kind: "task"));
        Assert.Contains("plan", error.Message);
    }

    [Fact]
    public void The_kind_keys_are_the_fixed_english_ones()
    {
        Assert.Equal(DocumentKind.Plan, DocumentKindInput.Resolve(" Plan ", false, null));
        Assert.Throws<McpException>(() => DocumentKindInput.Resolve("task", false, null));
        Assert.Equal(
            ["note", "analysis", "specification", "plan", "decision", "summary", "meeting", "risk", "source", "runbook", "incident", "regulation"],
            DocumentKinds.Ordered.Select(DocumentKinds.Key).ToList());
    }
}
