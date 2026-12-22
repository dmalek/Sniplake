using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Core.Settings;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

/// <summary>The server only works on a workspace the user has allowed, so switching workspaces never opens another one.</summary>
public class McpWorkspaceAccessTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    /// <summary>A second workspace with one document, not allowed for MCP.</summary>
    private static (string Root, Workspace Workspace) AddSecondWorkspace(McpTestEnvironment env, bool allow = false)
    {
        var root = Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "private");
        Directory.CreateDirectory(Path.Combine(root, "projects", McpTestEnvironment.ProjectName));
        Directory.CreateDirectory(Path.Combine(root, "templates"));
        File.WriteAllText(Path.Combine(root, "projects", McpTestEnvironment.ProjectName, "privatno.md"), "---\n_title: Privatno\n---\ntajni tekst o kruskama");

        var workspace = new Workspace("Privatno", root) { McpEnabled = allow, McpFocusedProject = McpTestEnvironment.ProjectName };
        env.WriteSettings(s =>
        {
            s.Workspaces.Add(workspace);
        });
        return (root, workspace);
    }

    [Fact]
    public async Task A_workspace_that_is_not_allowed_is_refused_by_every_tool()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("SQL", "Upit", "tekst");
        env.WriteWorkspace(s => { s.McpEnabled = false; s.McpAllowCreate = true; });

        var calls = new Func<Task>[]
        {
            () => new DocumentTools(env.Context).SearchDocuments("tekst"),
            () => new DocumentTools(env.Context).GetDocument("SQL/upit.md"),
            () => new FolderTools(env.Context).ListFolders(),
            () => new TemplateTools(env.Context).ListTemplates(),
            () => new RenderDocumentTools(env.Context).RenderDocument("SQL/upit.md"),
            () => new CreateDocumentTools(env.Context).CreateDocument("Novi", "tekst"),
        };

        foreach (var call in calls)
        {
            var ex = await Assert.ThrowsAsync<McpException>(call);
            Assert.Contains("disabled", ex.Message);
            Assert.Contains("Sniplake settings", ex.Message);
            Assert.Contains("'Test'", ex.Message);
        }

        Assert.Single(Directory.GetFiles(env.ProjectFolder, "*.md", SearchOption.AllDirectories)); // nothing was created
    }

    [Fact]
    public async Task Get_workspace_still_answers_and_says_the_workspace_is_not_allowed()
    {
        using var env = new McpTestEnvironment();
        env.WriteWorkspace(s => s.McpEnabled = false);

        var info = Parse(await new WorkspaceTools(env.Context).GetWorkspace());

        Assert.Equal("Test", info.GetProperty("workspace").GetString());
        Assert.True(info.GetProperty("state").GetProperty("enabled").GetBoolean() == false);
        Assert.False(info.GetProperty("state").GetProperty("workspaceAllowed").GetBoolean());
        Assert.Contains("disabled", info.GetProperty("message").GetString());
        Assert.False(info.TryGetProperty("focus", out _));
    }

    [Fact]
    public async Task An_allowed_workspace_works_and_get_workspace_says_so()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Jedna", "tekst");

        var info = Parse(await new WorkspaceTools(env.Context).GetWorkspace());

        Assert.True(info.GetProperty("state").GetProperty("workspaceAllowed").GetBoolean());
        Assert.Equal(1, info.GetProperty("focus").GetProperty("documents").GetInt32());
    }

    [Fact]
    public async Task Switching_to_a_workspace_that_is_not_allowed_closes_it_and_switching_back_opens_the_first_again()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Posao", "tekst o jabukama");
        AddSecondWorkspace(env);
        var documents = new DocumentTools(env.Context);

        Assert.Equal(1, Parse(await documents.SearchDocuments("jabukama")).GetProperty("total").GetInt32());

        env.WriteSettings(s => s.ActiveWorkspace = "Privatno");
        var ex = await Assert.ThrowsAsync<McpException>(() => documents.SearchDocuments("kruskama"));
        Assert.Contains("disabled for workspace 'Privatno'", ex.Message);
        await Assert.ThrowsAsync<McpException>(() => documents.GetDocument("privatno.md"));

        env.WriteSettings(s => s.ActiveWorkspace = "Test");
        Assert.Equal(1, Parse(await documents.SearchDocuments("jabukama")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Allowing_the_second_workspace_in_the_settings_opens_it_on_the_next_call()
    {
        using var env = new McpTestEnvironment();
        var (_, workspace) = AddSecondWorkspace(env);
        env.WriteSettings(s => s.ActiveWorkspace = "Privatno");
        var documents = new DocumentTools(env.Context);
        await Assert.ThrowsAsync<McpException>(() => documents.SearchDocuments("kruskama"));

        env.WriteSettings(s => s.Workspaces.Single(w => w.Id == workspace.Id).McpEnabled = true);

        Assert.Equal(1, Parse(await documents.SearchDocuments("kruskama")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Renaming_an_allowed_workspace_keeps_its_permission()
    {
        using var env = new McpTestEnvironment();
        var documents = new DocumentTools(env.Context);
        await documents.SearchDocuments();

        env.WriteSettings(s =>
        {
            s.Workspaces[0].Name = "Posao 2";
            s.ActiveWorkspace = "Posao 2";
        });

        await documents.SearchDocuments(); // still allowed: no exception
        Assert.Equal("Posao 2", Parse(await new WorkspaceTools(env.Context).GetWorkspace()).GetProperty("workspace").GetString());
    }

    [Fact]
    public async Task Pointing_an_allowed_workspace_at_another_folder_takes_the_permission_back()
    {
        using var env = new McpTestEnvironment();
        var other = Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "novi-root");
        Directory.CreateDirectory(Path.Combine(other, "projects", McpTestEnvironment.ProjectName));
        File.WriteAllText(Path.Combine(other, "projects", McpTestEnvironment.ProjectName, "x.md"), "---\n_title: X\n---\ntekst");
        var documents = new DocumentTools(env.Context);
        await documents.SearchDocuments();

        // What the app does when the user edits the workspace's folder.
        var service = new SettingsService(env.SettingsPath);
        var settings = await service.LoadAsync();
        WorkspaceCatalog.Normalize(settings);
        WorkspaceCatalog.Update(settings, settings.Workspaces[0], "Test", other);
        await service.SaveAsync(settings);

        var ex = await Assert.ThrowsAsync<McpException>(() => documents.SearchDocuments());
        Assert.Contains("disabled", ex.Message);
    }

    [Fact]
    public async Task A_root_given_on_the_command_line_does_not_need_the_list()
    {
        using var env = new McpTestEnvironment();
        env.WriteWorkspace(s => s.McpEnabled = false);
        var (root, _) = AddSecondWorkspace(env);
        var context = new McpContext(new McpOptions(root, env.SettingsPath));

        var result = Parse(await new DocumentTools(context).SearchDocuments("kruskama"));

        Assert.Equal(1, result.GetProperty("total").GetInt32());
        Assert.True(Parse(await new WorkspaceTools(context).GetWorkspace()).GetProperty("state").GetProperty("workspaceAllowed").GetBoolean());
    }

    [Fact]
    public async Task A_workspace_that_is_allowed_but_with_the_server_off_is_still_off()
    {
        using var env = new McpTestEnvironment();
        env.WriteWorkspace(s => s.McpEnabled = false);

        var ex = await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).SearchDocuments());

        Assert.Contains("disabled", ex.Message);
    }

    [Fact]
    public async Task A_workspace_written_without_permissions_is_off()
    {
        using var env = new McpTestEnvironment();
        File.WriteAllText(env.SettingsPath,
            "{ \"ActiveWorkspace\": \"Test\", " +
            "\"Workspaces\": [ { \"Name\": \"Test\", \"Path\": " + JsonSerializer.Serialize(env.Root) + " } ] }");

        var ex = await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).SearchDocuments());

        Assert.Contains("disabled", ex.Message);
    }

    [Fact]
    public async Task The_refusal_does_not_reveal_where_the_workspace_is()
    {
        using var env = new McpTestEnvironment();
        env.WriteWorkspace(s => s.McpEnabled = false);

        var ex = await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).SearchDocuments());

        Assert.DoesNotContain(env.Root, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetTempPath().TrimEnd('\\'), ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
