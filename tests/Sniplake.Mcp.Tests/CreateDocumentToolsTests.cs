using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

public class CreateDocumentToolsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static McpTestEnvironment NewEnvironment(bool allowCreate = true)
    {
        var env = new McpTestEnvironment();
        env.WriteWorkspace(s =>
        {
            s.McpAllowCreate = allowCreate;
        });
        return env;
    }

    private static void AddFolder(McpTestEnvironment env, string folder) =>
        Directory.CreateDirectory(Path.Combine(env.ProjectFolder, folder));

    private static string[] DocumentFiles(McpTestEnvironment env) =>
        Directory.GetFiles(env.ProjectFolder, "*.md", SearchOption.AllDirectories)
            .Where(file => !file.Contains(".history")).ToArray(); // the versions the app keeps are not documents

    private static List<string?> Strings(JsonElement array) => array.EnumerateArray().Select(e => e.GetString()).ToList();

    // ---- The happy path ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Creates_a_document_in_the_named_folder_with_the_tag_and_keeps_placeholders()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL/MSSQL");
        var content = "```sql\nSELECT * FROM {{tablica}} WHERE Id = {{id}}\n```";

        var result = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Upit po tablici", content, folder: "SQL/MSSQL"));

        Assert.True(result.GetProperty("created").GetBoolean());
        Assert.Equal("SQL/MSSQL/upit-po-tablici.md", result.GetProperty("path").GetString());
        Assert.Equal("SQL/MSSQL", result.GetProperty("folder").GetString());
        Assert.Equal(["mcp"], Strings(result.GetProperty("tags")));

        var document = Parse(await new DocumentTools(env.Context).GetDocument("SQL/MSSQL/upit-po-tablici.md"));
        Assert.Equal("Upit po tablici", document.GetProperty("title").GetString());
        Assert.Contains("{{tablica}}", document.GetProperty("content").GetString());
        Assert.Equal(["tablica", "id"], Strings(document.GetProperty("placeholders")));
        Assert.Contains("mcp", Strings(document.GetProperty("tags")));
    }

    [Fact]
    public async Task The_new_document_is_found_by_search_at_once()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        var documents = new DocumentTools(env.Context);
        await documents.SearchDocuments("jabuka"); // loads the index before the document exists

        await new CreateDocumentTools(env.Context).CreateDocument("Voce", "tekst o jabuka", folder: "SQL");

        Assert.Equal(1, Parse(await documents.SearchDocuments("jabuka")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task The_tag_comes_from_the_settings_and_extra_tags_are_added_once()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        env.WriteSettings(s => s.McpDocumentTag = "  ai ");

        var result = Parse(await new CreateDocumentTools(env.Context).CreateDocument(
            "Upit", "tekst", folder: "SQL", tags: ["izvjestaji", "IZVJESTAJI", "AI", " ", "sql"]));

        Assert.Equal(["ai", "izvjestaji", "sql"], Strings(result.GetProperty("tags")));
    }

    [Fact]
    public async Task A_second_document_with_the_same_title_gets_a_number_and_the_first_stays_as_it_was()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        var tools = new CreateDocumentTools(env.Context);

        var first = Parse(await tools.CreateDocument("Upit", "prvi tekst", folder: "SQL"));
        var firstFile = Path.Combine(env.ProjectFolder, "SQL", "upit.md");
        var before = File.ReadAllText(firstFile);
        var second = Parse(await tools.CreateDocument("Upit", "drugi tekst", folder: "SQL"));

        Assert.Equal("SQL/upit.md", first.GetProperty("path").GetString());
        Assert.NotEqual("SQL/upit.md", second.GetProperty("path").GetString());
        Assert.Equal(before, File.ReadAllText(firstFile));
        Assert.Equal(2, DocumentFiles(env).Length);
    }

    [Fact]
    public async Task Special_characters_in_the_title_and_text_survive()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        var title = "Izvještaj: \"šumski\" & {{x}} #1";

        var result = Parse(await new CreateDocumentTools(env.Context).CreateDocument(title, "tekst: s dvotočkom\n- stavka", folder: "SQL"));
        var document = Parse(await new DocumentTools(env.Context).GetDocument(result.GetProperty("path").GetString()!));

        Assert.Equal(title, document.GetProperty("title").GetString());
        Assert.Contains("tekst: s dvotočkom", document.GetProperty("content").GetString());
    }

    // ---- Switches and tag --------------------------------------------------------------------------------------

    [Fact]
    public async Task Is_refused_when_creating_is_switched_off()
    {
        using var env = NewEnvironment(allowCreate: false);
        AddFolder(env, "SQL");

        var ex = await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: "SQL"));

        Assert.Contains("switched off", ex.Message);
        Assert.Empty(DocumentFiles(env));
    }

    [Fact]
    public async Task Is_refused_when_the_server_is_off()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        env.WriteWorkspace(s => s.McpEnabled = false);

        var ex = await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: "SQL"));

        Assert.Contains("disabled", ex.Message);
        Assert.Empty(DocumentFiles(env));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a,b")]
    public async Task Is_refused_without_a_usable_tag(string tag)
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        env.WriteSettings(s => s.McpDocumentTag = tag);

        var ex = await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: "SQL"));

        Assert.Contains("needs a tag", ex.Message);
        Assert.Empty(DocumentFiles(env));
    }

    [Fact]
    public async Task Switching_creating_on_applies_to_the_next_call()
    {
        using var env = NewEnvironment(allowCreate: false);
        AddFolder(env, "SQL");
        var tools = new CreateDocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.CreateDocument("Upit", "tekst", folder: "SQL"));
        env.WriteWorkspace(s => s.McpAllowCreate = true);

        Assert.True(Parse(await tools.CreateDocument("Upit", "tekst", folder: "SQL")).GetProperty("created").GetBoolean());
    }

    // ---- Folder ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Without_a_folder_and_without_a_default_it_saves_at_the_top_level_of_the_project(string? folder)
    {
        using var env = NewEnvironment();

        var result = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Plan", "tekst", folder: folder));

        Assert.True(result.GetProperty("created").GetBoolean());
        Assert.Equal(string.Empty, result.GetProperty("folder").GetString());
        Assert.Single(DocumentFiles(env));
    }

    [Fact]
    public async Task A_named_folder_that_does_not_exist_is_refused_not_created()
    {
        using var env = NewEnvironment();
        AddFolder(env, "Planovi");

        var ex = await Assert.ThrowsAsync<McpException>(
            () => new CreateDocumentTools(env.Context).CreateDocument("Plan", "tekst", folder: "SQL/Nova"));

        Assert.Contains("never created", ex.Message);
        Assert.False(Directory.Exists(Path.Combine(env.ProjectFolder, "SQL")));
        Assert.Empty(DocumentFiles(env));
    }

    [Fact]
    public async Task A_misspelled_folder_is_answered_with_similar_folders()
    {
        using var env = NewEnvironment();
        AddFolder(env, "Planovi");
        AddFolder(env, "SQL");

        var ex = await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Plan", "tekst", folder: "Planvi"));

        Assert.Contains("Similar folders: Planovi", ex.Message);
        Assert.DoesNotContain("SQL", ex.Message);
    }

    [Theory]
    [InlineData("../other")]
    [InlineData("..\\other\\Posao")]
    [InlineData("other/../../x")]
    [InlineData("C:\\Windows")]
    [InlineData("/etc")]
    [InlineData("_attachments")]
    [InlineData("SQL/_attachments")]
    public async Task Unsafe_folders_are_refused(string folder)
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        AddFolder(env, "SQL/_attachments");

        var ex = await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: folder));

        Assert.Contains("Path is not allowed", ex.Message);
        Assert.Empty(DocumentFiles(env));
    }

    [Fact]
    public async Task A_folder_behind_a_symbolic_link_is_refused()
    {
        using var env = NewEnvironment();
        var outside = Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "outside");
        Directory.CreateDirectory(outside);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(env.ProjectFolder, "link"), outside);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return; // no privilege to create symbolic links here; nothing to check
        }

        await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: "link"));

        Assert.Empty(Directory.GetFiles(outside));
    }

    // ---- Templates ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_template_can_be_named_by_its_name_or_its_file_and_receives_the_content()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        File.WriteAllText(Path.Combine(env.Root, "templates", "ppp.md"),
            "---\n_name: PPP\n---\n# {{title}}\n\nPredlozak PPP\n\n{{content}}\n");
        var tools = new CreateDocumentTools(env.Context);

        var byName = Parse(await tools.CreateDocument("Prvi", "upit jedan", folder: "SQL", template: "ppp"));
        var byFile = Parse(await tools.CreateDocument("Drugi", "upit dva", folder: "SQL", template: "PPP.md"));

        Assert.Equal("PPP", byName.GetProperty("template").GetString());
        Assert.Equal("PPP", byFile.GetProperty("template").GetString());
        var document = Parse(await new DocumentTools(env.Context).GetDocument("SQL/prvi.md"));
        Assert.Contains("Predlozak PPP", document.GetProperty("content").GetString());
        Assert.Contains("upit jedan", document.GetProperty("content").GetString());
    }

    [Fact]
    public async Task An_unknown_template_is_refused_with_the_list_and_nothing_falls_back_to_the_default()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");

        var ex = await Assert.ThrowsAsync<McpException>(
            () => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: "SQL", template: "PPP"));

        Assert.Contains("no template 'PPP'", ex.Message);
        Assert.Contains("Default", ex.Message);
        Assert.Empty(DocumentFiles(env));
    }

    [Fact]
    public async Task A_template_without_the_content_placeholder_gets_the_text_at_the_end()
    {
        using var env = NewEnvironment();
        AddFolder(env, "Posao");
        File.WriteAllText(Path.Combine(env.Root, "templates", "todo.md"),
            "---\n_name: To-do\n_title: \"{{title}}\"\n---\n\n# Moji Zadaci\n\n## Koraci\n- [ ] \n- [ ] \n");
        var tools = new CreateDocumentTools(env.Context);

        var result = Parse(await tools.CreateDocument("Zadatak", "vazan tekst", folder: "Posao", template: "To-do", complete: false));

        Assert.Equal("To-do", result.GetProperty("template").GetString());
        var document = Parse(await new DocumentTools(env.Context).GetDocument("Posao/zadatak.md"));
        var content = document.GetProperty("content").GetString()!;
        Assert.Contains("# Moji Zadaci", content);
        Assert.Contains("vazan tekst", content);
        Assert.True(content.IndexOf("vazan tekst", StringComparison.Ordinal) > content.IndexOf("Koraci", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_default_template_of_a_folder_is_used_when_none_is_named()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        File.WriteAllText(Path.Combine(env.Root, "templates", "upit.md"),
            "---\n_name: Upit\nautor: Testni\n---\n## Upit\n\n{{content}}\n");
        File.WriteAllText(Path.Combine(env.Root, "templates", ".folders.json"), "{\"projects/Proj/SQL\":\"upit.md\"}");

        var result = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Prvi", "tekst", folder: "SQL"));

        Assert.Equal("Upit", result.GetProperty("template").GetString());
    }

    // ---- Input -------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("---\n_tags: [x]\n---\ntekst")]
    [InlineData("\n\n  ---\nostalo")]
    [InlineData("---")]
    public async Task Content_that_starts_like_a_document_header_is_refused(string content)
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");

        var ex = await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", content, folder: "SQL"));

        Assert.Contains("header", ex.Message);
        Assert.Empty(DocumentFiles(env));
    }

    [Fact]
    public async Task Dashes_further_down_are_fine()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");

        var result = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Upit", "prvi dio\n\n---\n\ndrugi dio", folder: "SQL"));

        Assert.True(result.GetProperty("created").GetBoolean());
        var document = Parse(await new DocumentTools(env.Context).GetDocument(result.GetProperty("path").GetString()!));
        Assert.Contains("drugi dio", document.GetProperty("content").GetString());
        Assert.Equal(["mcp"], Strings(document.GetProperty("tags")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("dva\nretka")]
    public async Task A_bad_title_is_refused(string title)
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");

        await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument(title, "tekst", folder: "SQL"));

        Assert.Empty(DocumentFiles(env));
    }

    [Fact]
    public async Task A_title_that_is_too_long_is_refused()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");

        await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument(new string('n', 201), "tekst", folder: "SQL"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n ")]
    public async Task Empty_content_is_refused(string content)
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");

        await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", content, folder: "SQL"));

        Assert.Empty(DocumentFiles(env));
    }

    [Fact]
    public async Task Content_that_is_too_long_is_refused_and_the_limit_itself_is_accepted()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        var tools = new CreateDocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.CreateDocument("Veliki", new string('x', 200_001), folder: "SQL"));
        Assert.Empty(DocumentFiles(env));

        var ok = Parse(await tools.CreateDocument("Granica", new string('x', 200_000), folder: "SQL"));
        Assert.True(ok.GetProperty("created").GetBoolean());
    }

    [Fact]
    public async Task Bad_tags_are_refused()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        var tools = new CreateDocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.CreateDocument("Upit", "tekst", folder: "SQL", tags: ["a,b"]));
        await Assert.ThrowsAsync<McpException>(() => tools.CreateDocument("Upit", "tekst", folder: "SQL", tags: [new string('t', 101)]));
        await Assert.ThrowsAsync<McpException>(() => tools.CreateDocument("Upit", "tekst", folder: "SQL",
            tags: Enumerable.Range(0, 21).Select(i => "t" + i).ToArray()));
        Assert.Empty(DocumentFiles(env));
    }

    // ---- Secrets -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Server=db01;Database=Narudzbe;User Id=sa;Password=Tajna123!;")]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----\nMIIE\n-----END RSA PRIVATE KEY-----")]
    [InlineData("password: hunter2")]
    public async Task A_secret_in_the_content_is_refused_with_a_pointer_to_a_password_manager_and_nothing_is_saved(string content)
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");

        var ex = await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Veza", content, folder: "SQL"));

        Assert.Contains("password manager", ex.Message);
        Assert.DoesNotContain("Tajna123", ex.Message);
        Assert.DoesNotContain("hunter2", ex.Message);
        Assert.Empty(DocumentFiles(env));
    }

    [Fact]
    public async Task A_secret_in_the_title_or_a_tag_is_refused_too()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        var tools = new CreateDocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.CreateDocument("AKIAIOSFODNN7EXAMPLE", "tekst", folder: "SQL"));
        await Assert.ThrowsAsync<McpException>(() => tools.CreateDocument("Upit", "tekst", folder: "SQL", tags: ["ghp_abcdefghijklmnopqrstuvwxyz0123456789"]));
        Assert.Empty(DocumentFiles(env));
    }

    [Fact]
    public async Task Ordinary_sql_that_mentions_passwords_is_saved()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        var content = "```sql\nSELECT Ime FROM Korisnici WHERE password IS NULL;\nUPDATE Korisnici SET password = @password WHERE Id = @id;\n```";

        var result = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Upiti o lozinkama", content, folder: "SQL"));

        Assert.True(result.GetProperty("created").GetBoolean());
    }

    // ---- Record of writes --------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_document_written_is_recorded_without_its_text()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        var logPath = Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "mcp.log");

        await new CreateDocumentTools(env.Context).CreateDocument("Upit", "vrlo-posebna-recenica-u-tekstu", folder: "SQL");

        var log = File.ReadAllText(logPath);
        Assert.Contains("create_document", log);
        Assert.Contains("SQL/upit.md", log);
        Assert.Contains("Test", log); // the workspace
        Assert.DoesNotContain("vrlo-posebna-recenica-u-tekstu", log);
        Assert.Single(log.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task A_refused_call_leaves_no_record()
    {
        using var env = NewEnvironment(allowCreate: false);
        AddFolder(env, "SQL");

        await Assert.ThrowsAsync<McpException>(() => new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: "SQL"));

        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "mcp.log")));
    }

    [Fact]
    public async Task A_record_that_cannot_be_written_does_not_stop_the_document_from_being_saved()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        // The "folder" of this log path is a file, so it can never be created.
        var context = new McpContext(new McpOptions(null, env.SettingsPath, LogPath: Path.Combine(env.SettingsPath, "mcp.log")));

        var result = Parse(await new CreateDocumentTools(context).CreateDocument("Upit", "tekst", folder: "SQL"));

        Assert.True(result.GetProperty("created").GetBoolean());
        Assert.Single(DocumentFiles(env));
    }

    [Fact]
    public void The_log_path_can_be_set_on_the_command_line()
    {
        var options = McpOptions.Parse(["--log", "D:\\x\\mcp.log", "--settings", "D:\\s\\settings.json"]);

        Assert.Equal("D:\\x\\mcp.log", options.EffectiveLogPath);
        Assert.Equal(Path.Combine("D:\\s", "mcp.log"), McpOptions.Parse(["--settings", "D:\\s\\settings.json"]).EffectiveLogPath);
    }

    // ---- The rest of the workspace stays as it was ---------------------------------------------

    [Fact]
    public async Task Nothing_outside_the_new_document_changes()
    {
        using var env = NewEnvironment();
        AddFolder(env, "SQL");
        Directory.CreateDirectory(Path.Combine(env.Root, "actions", "Posao"));
        File.WriteAllText(Path.Combine(env.Root, "actions", "Posao", "a3f9c2e1.bin"), "binary");
        var settingsBefore = File.ReadAllBytes(env.SettingsPath);

        await new CreateDocumentTools(env.Context).CreateDocument("Upit", "tekst", folder: "SQL");

        Assert.Equal("binary", File.ReadAllText(Path.Combine(env.Root, "actions", "Posao", "a3f9c2e1.bin")));
        Assert.Single(Directory.GetFiles(Path.Combine(env.Root, "actions"), "*", SearchOption.AllDirectories));
        Assert.Equal(settingsBefore, File.ReadAllBytes(env.SettingsPath));
        Assert.Single(DocumentFiles(env));
    }

    [Fact]
    public async Task Get_workspace_reports_that_a_write_tool_exists()
    {
        using var env = NewEnvironment();

        var state = Parse(await new WorkspaceTools(env.Context).GetWorkspace()).GetProperty("state");

        Assert.True(state.GetProperty("writeToolsAvailable").GetBoolean());
        Assert.Equal("on", state.GetProperty("createDocuments").GetString());
    }
}
