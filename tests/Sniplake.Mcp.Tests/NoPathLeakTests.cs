using ModelContextProtocol;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

/// <summary>
/// The assistant must never learn where the documents are stored on disk: no answer of any tool, successful or refused,
/// may contain the root folder, the folders around it or the temp folder the tests run in. (A document's own text is the
/// user's and is not touched.)
/// </summary>
public class NoPathLeakTests
{
    private static void AssertNoPath(McpTestEnvironment env, string answer)
    {
        var forbidden = new List<string>
        {
            env.Root,
            Path.GetDirectoryName(env.Root)!,
            Path.GetFileName(Path.GetDirectoryName(env.Root))!, // the unique folder name
            Path.GetTempPath().TrimEnd('\\', '/'),
            env.SettingsPath,
        };

        foreach (var path in forbidden)
        {
            Assert.DoesNotContain(path, answer, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(path.Replace("\\", "\\\\"), answer, StringComparison.OrdinalIgnoreCase); // as written in JSON
            Assert.DoesNotContain(path.Replace('\\', '/'), answer, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static async Task<string> ErrorOf(Func<Task<string>> call)
    {
        var ex = await Assert.ThrowsAsync<McpException>(call);
        return ex.Message;
    }

    [Fact]
    public async Task No_successful_answer_contains_a_physical_path()
    {
        using var env = new McpTestEnvironment();
        env.WriteWorkspace(s => { s.McpAllowCreate = true; });
        await env.AddDocumentAsync("SQL", "Upit", "SELECT * FROM {{tablica}}", "sql");
        File.WriteAllText(Path.Combine(env.Root, "templates", "ppp.md"), "---\n_name: PPP\n---\n{{content}}\n");

        var answers = new List<string>
        {
            await new WorkspaceTools(env.Context).GetWorkspace(),
            await new DocumentTools(env.Context).SearchDocuments("upit"),
            await new DocumentTools(env.Context).SearchDocuments(),
            await new DocumentTools(env.Context).GetDocument("SQL/upit.md"),
            await new FolderTools(env.Context).ListFolders(),
            await new TemplateTools(env.Context).ListTemplates(),
            await new RenderDocumentTools(env.Context).RenderDocument("SQL/upit.md", new() { ["tablica"] = "T" }),
            await new RenderDocumentTools(env.Context).RenderDocument("SQL/upit.md"),
            await new CreateDocumentTools(env.Context).CreateDocument("Novi", "tekst", folder: "SQL"),
            await new CreateDocumentTools(env.Context).CreateDocument("Drugi", "tekst", folder: "SQL", template: "PPP"),
        };

        foreach (var answer in answers)
        {
            AssertNoPath(env, answer);
        }
    }

    [Fact]
    public async Task Get_workspace_gives_the_name_and_state_but_no_path_in_any_state()
    {
        using var env = NewEnvironmentWithWorkspaceNamed("Posao");
        var tools = new WorkspaceTools(env.Context);

        AssertNoPath(env, await tools.GetWorkspace());

        env.WriteWorkspace(s => s.McpEnabled = false);
        AssertNoPath(env, await tools.GetWorkspace());

        File.WriteAllText(env.SettingsPath, "{ not json");
        AssertNoPath(env, await tools.GetWorkspace());

        File.Delete(env.SettingsPath);
        AssertNoPath(env, await tools.GetWorkspace());
    }

    private static McpTestEnvironment NewEnvironmentWithWorkspaceNamed(string name)
    {
        var env = new McpTestEnvironment();
        env.WriteSettings(s => s.Workspaces[0].Name = s.ActiveWorkspace = name);
        return env;
    }

    [Fact]
    public async Task No_refusal_contains_a_physical_path()
    {
        using var env = new McpTestEnvironment();
        env.WriteWorkspace(s => { s.McpAllowCreate = true; });
        await env.AddDocumentAsync("SQL", "Upit", "tekst");
        var errors = new List<string>
        {
            await ErrorOf(() => new DocumentTools(env.Context).GetDocument("SQL/nema.md")),
            await ErrorOf(() => new DocumentTools(env.Context).GetDocument("../other/x.md")),
            await ErrorOf(() => new DocumentTools(env.Context).GetDocument(Path.Combine(env.ProjectFolder, "SQL", "upit.md"))),
            await ErrorOf(() => new DocumentTools(env.Context).SearchDocuments("x", folder: env.Root)),
            await ErrorOf(() => new RenderDocumentTools(env.Context).RenderDocument("nema.md")),
            await ErrorOf(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst")),
            await ErrorOf(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: "Nema/Nista")),
            await ErrorOf(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: env.Root)),
            await ErrorOf(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: "SQL", template: "Nepostojeci")),
        };

        env.WriteWorkspace(s => s.McpEnabled = false);
        errors.Add(await ErrorOf(() => new DocumentTools(env.Context).GetDocument("SQL/upit.md")));
        errors.Add(await ErrorOf(() => new FolderTools(env.Context).ListFolders()));

        File.WriteAllText(env.SettingsPath, "{ not json");
        errors.Add(await ErrorOf(() => new DocumentTools(env.Context).SearchDocuments()));

        foreach (var error in errors)
        {
            AssertNoPath(env, error);
        }
    }

    [Fact]
    public async Task A_document_with_a_broken_header_is_reported_without_its_path()
    {
        using var env = new McpTestEnvironment();
        File.WriteAllText(Path.Combine(env.ProjectFolder, "pokvarena.md"), "---\n_title: [nezatvoreno\n_tags: {{\n---\ntekst\n");

        var error = await ErrorOf(() => new DocumentTools(env.Context).GetDocument("pokvarena.md"));

        Assert.Contains("cannot be read", error);
        AssertNoPath(env, error);
    }

    [Fact]
    public async Task A_document_that_cannot_be_opened_gives_a_plain_message_without_the_exception_text()
    {
        using var env = new McpTestEnvironment();
        var document = await env.AddDocumentAsync("", "Zakljucana", "tekst");
        var file = Path.Combine(env.ProjectFolder, document.FileName!);

        using var hold = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var read = await ErrorOf(() => new DocumentTools(env.Context).GetDocument(document.RelativePath!));
        var render = await ErrorOf(() => new RenderDocumentTools(env.Context).RenderDocument(document.RelativePath!));

        foreach (var error in new[] { read, render })
        {
            Assert.Contains("file access problem", error);
            Assert.DoesNotContain("process cannot access", error);
            AssertNoPath(env, error);
        }
    }

    [Fact]
    public async Task A_document_that_cannot_be_saved_gives_a_plain_message_and_nothing_is_saved()
    {
        using var env = new McpTestEnvironment();
        env.WriteWorkspace(s => s.McpAllowCreate = true);
        Directory.CreateDirectory(Path.Combine(env.ProjectFolder, "SQL"));
        // A file where the new document would go, held open so that it cannot be replaced.
        using var hold = new FileStream(Path.Combine(env.ProjectFolder, "SQL", "upit.md.tmp"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        var error = await ErrorOf(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: "SQL"));

        Assert.Contains("file access problem", error);
        AssertNoPath(env, error);
        Assert.Empty(Directory.GetFiles(Path.Combine(env.ProjectFolder, "SQL"), "*.md"));
    }

    [Fact]
    public async Task The_server_instructions_name_the_workspace_but_not_its_folder()
    {
        using var env = new McpTestEnvironment();
        var session = await env.Context.OpenAsync();

        var text = McpInstructions.Build(session.WorkspaceName);

        Assert.Contains("Test", text);
        AssertNoPath(env, text);
    }
}
