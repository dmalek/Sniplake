using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

public class SecurityTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    // ---- Paths ---------------------------------------------------------------------------------------

    [Theory]
    [InlineData("other/Posao/a3f9c2e1.bin")]
    [InlineData("../other/Posao/a3f9c2e1.bin")]
    [InlineData("..\\other\\Posao\\a3f9c2e1.bin")]
    [InlineData("../other/Posao/tajna.md")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("/etc/passwd")]
    [InlineData("_attachments/slika.md")]
    public async Task Get_document_refuses_other_places_and_unsafe_paths(string path)
    {
        using var env = new McpTestEnvironment();
        var tools = new DocumentTools(env.Context);

        var ex = await Assert.ThrowsAsync<McpException>(() => tools.GetDocument(path));

        Assert.Contains("Path is not allowed", ex.Message);
    }

    [Fact]
    public async Task Documents_of_other_projects_never_show_up_in_search_folders_or_counts()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Javna", "tekst o jabukama");
        Directory.CreateDirectory(Path.Combine(env.Root, "projects", "Posao", "Plans"));
        File.WriteAllText(Path.Combine(env.Root, "projects", "Posao", "Plans", "tajna.md"), "---\n_title: Tajna\n---\ntekst o jabukama");

        var search = Parse(await new DocumentTools(env.Context).SearchDocuments("jabukama"));
        var folders = await new FolderTools(env.Context).ListFolders();
        var workspace = Parse(await new WorkspaceTools(env.Context).GetWorkspace());

        Assert.Equal(1, search.GetProperty("total").GetInt32());
        Assert.DoesNotContain("Posao", folders);
        Assert.Equal(1, workspace.GetProperty("focus").GetProperty("documents").GetInt32());
    }

    [Fact]
    public async Task Search_refuses_unsafe_folder_filters()
    {
        using var env = new McpTestEnvironment();
        var tools = new DocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.SearchDocuments("x", folder: "../other"));
        await Assert.ThrowsAsync<McpException>(() => tools.SearchDocuments("x", folder: "C:\\"));
    }

    [Fact]
    public async Task Documents_behind_a_symbolic_link_are_neither_readable_nor_listed()
    {
        using var env = new McpTestEnvironment();
        var outside = Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "izvana.md"), "---\n_title: Izvana\n---\ntekst o kruskama");
        await env.AddDocumentAsync("", "Obicna", "tekst o kruskama");

        try
        {
            Directory.CreateSymbolicLink(Path.Combine(env.ProjectFolder, "link"), outside);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return; // no privilege to create symbolic links here; nothing to check
        }

        var documents = new DocumentTools(env.Context);
        var search = Parse(await documents.SearchDocuments("kruskama"));
        var folders = await new FolderTools(env.Context).ListFolders();

        Assert.Equal(1, search.GetProperty("total").GetInt32());
        Assert.DoesNotContain("link", folders);
        await Assert.ThrowsAsync<McpException>(() => documents.GetDocument("link/izvana.md"));
    }

    // ---- Secrets -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Header_fields_are_not_returned_even_in_a_plain_document()
    {
        using var env = new McpTestEnvironment();
        var document = new Document { Title = "Server", Content = "opis servera" };
        document.Fields["host"] = "db01";
        document.Fields["lozinka"] = "SuperTajna123";
        document.Fields["_fields"] = new Dictionary<object, object?> { ["lozinka"] = new Dictionary<object, object?> { ["type"] = "secret" } };
        await env.Repository.SaveAsync(document);
        var tools = new DocumentTools(env.Context);

        var json = await tools.GetDocument("server.md");
        var parsed = Parse(json);

        Assert.DoesNotContain("SuperTajna123", json);
        Assert.DoesNotContain("db01", json);
        Assert.False(parsed.TryGetProperty("fields", out _));
    }

    // ---- Server on or off --------------------------------------------------------------------------------------

    [Fact]
    public async Task A_disabled_server_refuses_every_tool_and_says_where_to_enable_it()
    {
        using var env = new McpTestEnvironment(enabled: false);
        await env.AddDocumentAsync("", "Bilješka", "tekst");

        var calls = new Func<Task>[]
        {
            () => new DocumentTools(env.Context).SearchDocuments("tekst"),
            () => new DocumentTools(env.Context).GetDocument("biljeska.md"),
            () => new FolderTools(env.Context).ListFolders(),
            () => new TemplateTools(env.Context).ListTemplates(),
        };

        foreach (var call in calls)
        {
            var ex = await Assert.ThrowsAsync<McpException>(call);
            Assert.Contains("disabled", ex.Message);
            Assert.Contains("Sniplake settings", ex.Message);
        }
    }

    [Fact]
    public async Task Get_workspace_still_answers_when_the_server_is_off()
    {
        using var env = new McpTestEnvironment(enabled: false);

        var info = Parse(await new WorkspaceTools(env.Context).GetWorkspace());

        Assert.False(info.GetProperty("state").GetProperty("enabled").GetBoolean());
        Assert.Equal("Test", info.GetProperty("workspace").GetString());
        Assert.Contains("disabled", info.GetProperty("message").GetString());
        Assert.False(info.TryGetProperty("focus", out _));
    }

    [Fact]
    public async Task Switching_the_server_on_or_off_applies_to_the_next_call()
    {
        using var env = new McpTestEnvironment(enabled: false);
        await env.AddDocumentAsync("", "Bilješka", "tekst");
        var tools = new DocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.SearchDocuments("tekst"));

        env.WriteSettings(s => s.Workspaces[0].McpEnabled = true);
        Assert.Equal(1, Parse(await tools.SearchDocuments("tekst")).GetProperty("total").GetInt32());

        env.WriteSettings(s => s.Workspaces[0].McpEnabled = false);
        await Assert.ThrowsAsync<McpException>(() => tools.SearchDocuments("tekst"));
    }

    [Fact]
    public async Task A_workspace_that_is_switched_off_opens_nothing()
    {
        using var env = new McpTestEnvironment();
        env.WriteWorkspace(s => s.McpEnabled = false);

        var ex = await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).SearchDocuments("x"));

        Assert.Contains("disabled for workspace 'Test'", ex.Message);
    }

    [Fact]
    public async Task An_unreadable_settings_file_counts_as_off_and_is_left_exactly_as_it_is()
    {
        using var env = new McpTestEnvironment();
        File.WriteAllText(env.SettingsPath, "{ this is not json");
        var tools = new DocumentTools(env.Context);

        var ex = await Assert.ThrowsAsync<McpException>(() => tools.SearchDocuments("x"));

        Assert.Contains("could not be read", ex.Message);
        Assert.Equal("{ this is not json", File.ReadAllText(env.SettingsPath));
        Assert.False(File.Exists(env.SettingsPath + ".bad"));
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(env.SettingsPath)!, "settings.json*"));
    }

    [Fact]
    public async Task A_missing_settings_file_means_no_workspace_and_is_not_created()
    {
        using var env = new McpTestEnvironment();
        File.Delete(env.SettingsPath);
        var tools = new DocumentTools(env.Context);

        var ex = await Assert.ThrowsAsync<McpException>(() => tools.SearchDocuments("x"));

        Assert.Contains("no workspace configured", ex.Message);
        Assert.False(File.Exists(env.SettingsPath));
    }

    [Fact]
    public async Task Enabled_without_any_workspace_asks_the_user_to_set_one_up()
    {
        using var env = new McpTestEnvironment();
        env.WriteSettings(s => { s.Workspaces = []; s.ActiveWorkspace = null; });

        var ex = await Assert.ThrowsAsync<McpException>(() => new DocumentTools(env.Context).SearchDocuments("x"));

        Assert.Contains("no workspace", ex.Message);
    }

    // ---- Workspaces ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Changing_the_active_workspace_changes_what_the_next_call_reads()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Prva", "tekst u prvom");

        var second = Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "second");
        foreach (var folder in new[] { "projects/Proj", "templates" })
        {
            Directory.CreateDirectory(Path.Combine(second, folder));
        }
        File.WriteAllText(Path.Combine(second, "projects", McpTestEnvironment.ProjectName, "druga.md"), "---\n_title: Druga\n---\ntekst u drugom");
        env.WriteSettings(s =>
        {
            var other = new Workspace("Drugi", second) { McpEnabled = true, McpFocusedProject = McpTestEnvironment.ProjectName };
            s.Workspaces.Add(other);
        });

        var documents = new DocumentTools(env.Context);
        var workspace = new WorkspaceTools(env.Context);
        Assert.Equal("Prva", Parse(await documents.SearchDocuments()).GetProperty("results")[0].GetProperty("title").GetString());
        Assert.Equal("Test", Parse(await workspace.GetWorkspace()).GetProperty("workspace").GetString());

        env.WriteSettings(s => s.ActiveWorkspace = "Drugi");

        Assert.Equal("Druga", Parse(await documents.SearchDocuments()).GetProperty("results")[0].GetProperty("title").GetString());
        Assert.Equal("Drugi", Parse(await workspace.GetWorkspace()).GetProperty("workspace").GetString());
        await Assert.ThrowsAsync<McpException>(() => documents.GetDocument("prva.md"));
    }

    [Fact]
    public async Task The_root_override_wins_over_the_active_workspace()
    {
        using var env = new McpTestEnvironment();
        await env.AddDocumentAsync("", "Prva", "tekst");
        var other = Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "other");
        Directory.CreateDirectory(Path.Combine(other, "projects", McpTestEnvironment.ProjectName));
        File.WriteAllText(Path.Combine(other, "projects", McpTestEnvironment.ProjectName, "ina.md"), "---\n_title: Ina\n---\ntekst");
        var context = new McpContext(new McpOptions(other, env.SettingsPath));

        var result = Parse(await new DocumentTools(context).SearchDocuments());

        Assert.Equal("Ina", result.GetProperty("results")[0].GetProperty("title").GetString());
        Assert.Equal("(root override)", Parse(await new WorkspaceTools(context).GetWorkspace()).GetProperty("workspace").GetString());
    }

    [Fact]
    public void Options_are_read_from_the_command_line()
    {
        var options = McpOptions.Parse(["--root", "D:\\data", "--settings", "D:\\s.json", "--other"]);

        Assert.Equal("D:\\data", options.RootOverride);
        Assert.Equal("D:\\s.json", options.SettingsPath);

        var defaults = McpOptions.Parse([]);
        Assert.Null(defaults.RootOverride);
        Assert.EndsWith(Path.Combine("Sniplake", "settings.json"), defaults.SettingsPath);
    }

    [Fact]
    public async Task The_server_never_writes_the_settings_file()
    {
        using var env = new McpTestEnvironment();
        var before = File.ReadAllBytes(env.SettingsPath);
        var modified = File.GetLastWriteTimeUtc(env.SettingsPath);

        await new WorkspaceTools(env.Context).GetWorkspace();
        await new DocumentTools(env.Context).SearchDocuments();

        Assert.Equal(before, File.ReadAllBytes(env.SettingsPath));
        Assert.Equal(modified, File.GetLastWriteTimeUtc(env.SettingsPath));
    }
}
