using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

public class UpdateDocumentToolsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private static McpTestEnvironment NewEnvironment(bool allowEdit = true)
    {
        var env = new McpTestEnvironment();
        env.WriteWorkspace(s => s.McpAllowEdit = allowEdit);
        return env;
    }

    private static async Task<string> VersionOf(McpTestEnvironment env, string path) =>
        Parse(await new DocumentTools(env.Context).GetDocument(path)).GetProperty("version").GetString()!;

    private static async Task<Document> Reload(McpTestEnvironment env, Document document) =>
        (await env.Repository.LoadAsync(document.RelativePath!))!;

    private static string BackupFolder(McpTestEnvironment env) =>
        Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "mcp-backups");

    private static string[] Backups(McpTestEnvironment env) =>
        Directory.Exists(BackupFolder(env)) ? Directory.GetFiles(BackupFolder(env), "*.md", SearchOption.AllDirectories) : [];

    private static List<string?> Strings(JsonElement array) => array.EnumerateArray().Select(e => e.GetString()).ToList();

    // ---- Replace part of the text -------------------------------------------------------------------------------

    [Fact]
    public async Task Replaces_part_of_the_text_and_keeps_a_backup()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("SQL", "Upit", "prvi tekst\ndrugi redak", "mcp");
        var tools = new UpdateDocumentTools(env.Context);

        var result = Parse(await tools.UpdateDocument(document.RelativePath!, replace: new UpdateDocumentTools.TextReplacement { Old = "drugi", New = "treci" }));

        Assert.Equal(["text replaced"], Strings(result.GetProperty("changed")));
        var saved = await Reload(env, document);
        Assert.Contains("prvi tekst", saved.Content);
        Assert.Contains("treci redak", saved.Content);
        Assert.DoesNotContain("drugi", saved.Content);
        Assert.Single(Backups(env));
    }

    [Fact]
    public async Task Replace_needs_a_unique_match_unless_all_is_set()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "a b a", "mcp");
        var tools = new UpdateDocumentTools(env.Context);

        var ex = await Assert.ThrowsAsync<McpException>(() =>
            tools.UpdateDocument(document.RelativePath!, replace: new UpdateDocumentTools.TextReplacement { Old = "a", New = "x" }));
        Assert.Contains("more than once", ex.Message);
        var missing = await Assert.ThrowsAsync<McpException>(() =>
            tools.UpdateDocument(document.RelativePath!, replace: new UpdateDocumentTools.TextReplacement { Old = "zzz", New = "x" }));
        Assert.Contains("not found", missing.Message);

        await tools.UpdateDocument(document.RelativePath!, replace: new UpdateDocumentTools.TextReplacement { Old = "a", New = "x", All = true });
        Assert.Equal("x b x", (await Reload(env, document)).Content.Trim());
    }

    [Fact]
    public async Task Replace_cannot_be_combined_with_append_and_refuses_secrets()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");
        var tools = new UpdateDocumentTools(env.Context);
        var patch = new UpdateDocumentTools.TextReplacement { Old = "tekst", New = "novo" };

        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, append: "x", replace: patch));
        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!,
            replace: new UpdateDocumentTools.TextReplacement { Old = "tekst", New = "password=Tajna123!" }));
        Assert.Equal("tekst", (await Reload(env, document)).Content.Trim());
    }

    [Fact]
    public async Task Get_document_without_meta_returns_only_path_version_and_content()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");

        var result = Parse(await new DocumentTools(env.Context).GetDocument(document.RelativePath!, meta: false));

        Assert.Equal("tekst", result.GetProperty("content").GetString()!.Trim());
        Assert.True(result.TryGetProperty("version", out _));
        Assert.False(result.TryGetProperty("tags", out _));
        Assert.False(result.TryGetProperty("title", out _));
    }

    // ---- Append ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Appends_text_and_keeps_everything_else()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("SQL", "Upit", "prvi tekst", "mcp", "sql");
        var tools = new UpdateDocumentTools(env.Context);
        var before = await VersionOf(env, document.RelativePath!);

        var result = Parse(await tools.UpdateDocument(document.RelativePath!, version: before, append: "dopisano na kraju"));

        Assert.True(result.GetProperty("updated").GetBoolean());
        Assert.Equal(["text appended"], Strings(result.GetProperty("changed")));
        var saved = await Reload(env, document);
        Assert.Contains("prvi tekst", saved.Content);
        Assert.EndsWith("dopisano na kraju", saved.Content.TrimEnd());
        Assert.Equal("Upit", saved.Title);
        Assert.Equal(["mcp", "sql"], saved.Tags);
        Assert.Empty(Backups(env)); // nothing is lost by appending, so no copy
    }

    [Fact]
    public async Task Appending_without_a_version_is_allowed_but_a_wrong_one_is_not()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "prvi", "mcp");
        var tools = new UpdateDocumentTools(env.Context);

        await tools.UpdateDocument(document.RelativePath!, append: "drugi");
        var ex = await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, version: "0123456789abcdef", append: "treci"));

        Assert.Contains("changed after you read it", ex.Message);
        Assert.DoesNotContain("treci", (await Reload(env, document)).Content);
    }

    [Fact]
    public async Task The_version_in_the_answer_is_the_one_get_document_gives_next_so_changes_can_follow_each_other()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "prvi", "mcp");
        var tools = new UpdateDocumentTools(env.Context);

        var first = Parse(await tools.UpdateDocument(document.RelativePath!, append: "drugi"));
        var version = first.GetProperty("version").GetString();

        Assert.Equal(await VersionOf(env, document.RelativePath!), version);
        var second = Parse(await tools.UpdateDocument(document.RelativePath!, version: version, append: "treci"));
        Assert.True(second.GetProperty("updated").GetBoolean());
    }

    [Fact]
    public async Task Appended_dashes_cannot_make_a_second_header()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "prvi", "mcp");

        await new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, append: "---\n_tags: [tajni]\n_title: Zamijenjen\n---\nostatak");

        var saved = await Reload(env, document);
        Assert.Equal("Upit", saved.Title);
        Assert.Equal(["mcp"], saved.Tags);
        Assert.Contains("_tags: [tajni]", saved.Content);
    }

    // ---- Replace -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Replaces_the_text_after_keeping_a_copy_of_the_old_document_outside_the_workspace()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("SQL", "Upit", "stari tekst koji se ne smije izgubiti", "mcp");
        var version = await VersionOf(env, document.RelativePath!);

        var result = Parse(await new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, version: version, content: "novi tekst"));

        Assert.Equal(["text replaced"], Strings(result.GetProperty("changed")));
        var saved = await Reload(env, document);
        Assert.Equal("novi tekst", saved.Content.Trim());
        Assert.Equal("Upit", saved.Title);

        var copy = Assert.Single(Backups(env));
        Assert.Contains("stari tekst koji se ne smije izgubiti", File.ReadAllText(copy));
        Assert.DoesNotContain(env.Root, copy, StringComparison.OrdinalIgnoreCase);
        Assert.False(copy.StartsWith(env.Root, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Only_the_last_ten_copies_of_a_document_are_kept()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst 0", "mcp");
        var tools = new UpdateDocumentTools(env.Context);

        for (var i = 1; i <= 13; i++)
        {
            var version = await VersionOf(env, document.RelativePath!);
            await tools.UpdateDocument(document.RelativePath!, version: version, content: $"tekst {i}");
        }

        var copies = Backups(env);
        Assert.Equal(DocumentBackup.CopiesPerDocument, copies.Length);
        // The oldest ("tekst 0" to "tekst 2") are gone, the newest copy holds the text before the last change.
        Assert.DoesNotContain(copies, c => File.ReadAllText(c).Contains("tekst 0"));
        Assert.Contains(copies, c => File.ReadAllText(c).Contains("tekst 12"));
    }

    [Fact]
    public async Task Copies_of_different_documents_are_kept_apart()
    {
        using var env = NewEnvironment();
        var a = await env.AddDocumentAsync("A", "Upit", "tekst a", "mcp");
        var b = await env.AddDocumentAsync("B", "Upit", "tekst b", "mcp");
        var tools = new UpdateDocumentTools(env.Context);

        await tools.UpdateDocument(a.RelativePath!, version: await VersionOf(env, a.RelativePath!), content: "novi a");
        await tools.UpdateDocument(b.RelativePath!, version: await VersionOf(env, b.RelativePath!), content: "novi b");

        Assert.Equal(2, Backups(env).Length);
        Assert.Equal(2, Backups(env).Select(Path.GetDirectoryName).Distinct().Count());
    }

    [Fact]
    public async Task Replacing_needs_the_version()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "stari", "mcp");

        var ex = await Assert.ThrowsAsync<McpException>(() => new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, content: "novi"));

        Assert.Contains("needs the version", ex.Message);
        Assert.Contains("stari", (await Reload(env, document)).Content);
        Assert.Empty(Backups(env));
    }

    [Fact]
    public async Task A_document_that_changed_after_it_was_read_is_not_overwritten()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "stari", "mcp");
        var version = await VersionOf(env, document.RelativePath!);

        // The user edits the document in Sniplake after the assistant read it.
        var edited = (await env.Repository.LoadAsync(document.RelativePath!))!;
        edited.Content = "korisnikova izmjena";
        await env.Repository.SaveAsync(edited);

        var ex = await Assert.ThrowsAsync<McpException>(
            () => new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, version: version, content: "asistentova zamjena"));

        Assert.Contains("Read it again", ex.Message);
        Assert.Contains("korisnikova izmjena", (await Reload(env, document)).Content);
        Assert.Empty(Backups(env));
    }

    [Fact]
    public async Task A_document_longer_than_get_document_shows_cannot_be_replaced_but_can_be_appended_to()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Dugacka", new string('x', ToolOutput.MaxContentChars + 100), "mcp");
        var tools = new UpdateDocumentTools(env.Context);
        var version = await VersionOf(env, document.RelativePath!);

        var ex = await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, version: version, content: "kratko"));
        Assert.Contains("Append", ex.Message);
        Assert.Equal(ToolOutput.MaxContentChars + 100, (await Reload(env, document)).Content.Trim().Length);

        var ok = Parse(await tools.UpdateDocument(document.RelativePath!, version: version, append: "kraj"));
        Assert.True(ok.GetProperty("updated").GetBoolean());
    }

    [Theory]
    [InlineData("---\n_tags: [x]\n---\ntekst")]
    [InlineData("\n  ---\nostalo")]
    public async Task Replacement_text_that_starts_like_a_header_is_refused(string content)
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "stari", "mcp");
        var version = await VersionOf(env, document.RelativePath!);

        var ex = await Assert.ThrowsAsync<McpException>(() => new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, version: version, content: content));

        Assert.Contains("header", ex.Message);
        Assert.Contains("stari", (await Reload(env, document)).Content);
    }

    [Fact]
    public async Task Dashes_further_down_are_fine_when_replacing()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "stari", "mcp");
        var version = await VersionOf(env, document.RelativePath!);

        await new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, version: version, content: "prvi dio\n\n---\n\ndrugi dio");

        Assert.Contains("drugi dio", (await Reload(env, document)).Content);
    }

    [Fact]
    public async Task Nothing_is_changed_when_the_safety_copy_cannot_be_made()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "stari", "mcp");
        var version = await VersionOf(env, document.RelativePath!);
        // A folder that can never be created: its parent is a file.
        var context = new McpContext(new McpOptions(null, env.SettingsPath, BackupPath: Path.Combine(env.SettingsPath, "copies")));

        var ex = await Assert.ThrowsAsync<McpException>(() => new UpdateDocumentTools(context).UpdateDocument(document.RelativePath!, version: version, content: "novi"));

        Assert.Contains("safety copy", ex.Message);
        Assert.Contains("stari", (await Reload(env, document)).Content);
    }

    // ---- Which documents ------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_document_without_the_tag_is_refused_and_left_alone()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Moja", "moj tekst", "sql");

        var ex = await Assert.ThrowsAsync<McpException>(() => new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, append: "dopis"));

        Assert.Contains("does not carry the tag 'mcp'", ex.Message);
        Assert.Contains("add that tag", ex.Message);
        Assert.Equal("moj tekst", (await Reload(env, document)).Content.Trim());
    }

    [Fact]
    public async Task Tagging_a_document_by_hand_opens_it_and_the_tag_is_compared_without_case()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Moja", "moj tekst", "sql");
        var tools = new UpdateDocumentTools(env.Context);
        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, append: "dopis"));

        var tagged = (await env.Repository.LoadAsync(document.RelativePath!))!;
        tagged.Tags.Add("MCP");
        await env.Repository.SaveAsync(tagged);

        Assert.True(Parse(await tools.UpdateDocument(document.RelativePath!, append: "dopis")).GetProperty("updated").GetBoolean());
    }

    [Fact]
    public async Task The_tag_comes_from_the_settings()
    {
        using var env = NewEnvironment();
        env.WriteSettings(s => s.McpDocumentTag = "ai");
        var withMcp = await env.AddDocumentAsync("", "Stara", "tekst", "mcp");
        var withAi = await env.AddDocumentAsync("", "Nova", "tekst", "ai");
        var tools = new UpdateDocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(withMcp.RelativePath!, append: "x"));
        Assert.True(Parse(await tools.UpdateDocument(withAi.RelativePath!, append: "x")).GetProperty("updated").GetBoolean());
    }

    // ---- Switches ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Is_refused_when_editing_is_switched_off()
    {
        using var env = NewEnvironment(allowEdit: false);
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");

        var ex = await Assert.ThrowsAsync<McpException>(() => new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, append: "x"));

        Assert.Contains("switched off", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a,b")]
    public async Task Without_a_usable_tag_no_document_can_be_changed_not_even_one_that_has_the_tag_mcp(string tag)
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");
        env.WriteSettings(s => s.McpDocumentTag = tag);

        var ex = await Assert.ThrowsAsync<McpException>(() => new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, append: "x"));

        Assert.Contains("needs a tag", ex.Message);
        Assert.Equal("tekst", (await Reload(env, document)).Content.Trim());
    }

    [Fact]
    public async Task Is_refused_when_the_server_is_off_or_the_workspace_is_not_allowed()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");
        var tools = new UpdateDocumentTools(env.Context);

        env.WriteWorkspace(s => s.McpEnabled = false);
        var notAllowed = await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, append: "x"));
        Assert.Contains("disabled", notAllowed.Message);

        env.WriteWorkspace(s => s.McpEnabled = false);
        var off = await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, append: "x"));
        Assert.Contains("disabled", off.Message);

        Assert.Equal("tekst", (await Reload(env, document)).Content.Trim());
    }

    [Fact]
    public async Task Switching_editing_on_applies_to_the_next_call()
    {
        using var env = NewEnvironment(allowEdit: false);
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");
        var tools = new UpdateDocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, append: "x"));
        env.WriteWorkspace(s => s.McpAllowEdit = true);

        Assert.True(Parse(await tools.UpdateDocument(document.RelativePath!, append: "x")).GetProperty("updated").GetBoolean());
    }

    // ---- Tags --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Adds_tags_without_a_version_and_the_tag_is_never_lost()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp", "sql");

        var result = Parse(await new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, tags: ["izvjestaji", "SQL", " "]));

        Assert.Equal(["tags added"], Strings(result.GetProperty("changed")));
        Assert.Equal(["mcp", "sql", "izvjestaji"], Strings(result.GetProperty("tags")));
        Assert.Equal("tekst", (await Reload(env, document)).Content.Trim());
    }

    [Fact]
    public async Task Text_and_tags_can_change_together_and_the_tag_stays_whatever_is_sent()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");

        var result = Parse(await new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, append: "dopis", tags: ["novi"]));

        Assert.Equal(["text appended", "tags added"], Strings(result.GetProperty("changed")));
        Assert.Equal(["mcp", "novi"], (await Reload(env, document)).Tags);
    }

    [Fact]
    public async Task Bad_tags_are_refused_and_nothing_changes()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");
        var tools = new UpdateDocumentTools(env.Context);

        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, tags: ["a,b"]));
        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, tags: [new string('t', 101)]));
        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, tags: Enumerable.Range(0, 21).Select(i => "t" + i).ToArray()));

        Assert.Equal(["mcp"], (await Reload(env, document)).Tags);
    }

    // ---- What is asked ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Asking_for_nothing_or_for_two_kinds_of_text_is_refused()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");
        var tools = new UpdateDocumentTools(env.Context);
        var version = await VersionOf(env, document.RelativePath!);

        var nothing = await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!));
        Assert.Contains("nothing to change", nothing.Message);

        var both = await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, version: version, content: "a", append: "b"));
        Assert.Contains("not both", both.Message);

        Assert.Equal("tekst", (await Reload(env, document)).Content.Trim());
    }

    [Theory]
    [InlineData("", null)]
    [InlineData(null, "   ")]
    public async Task Empty_text_is_refused(string? content, string? append)
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");
        var version = await VersionOf(env, document.RelativePath!);

        await Assert.ThrowsAsync<McpException>(
            () => new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, version: version, content: content, append: append));

        Assert.Equal("tekst", (await Reload(env, document)).Content.Trim());
    }

    [Fact]
    public async Task Text_that_would_make_the_document_too_long_is_refused()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", new string('x', 150_000), "mcp");
        var tools = new UpdateDocumentTools(env.Context);
        var version = await VersionOf(env, document.RelativePath!);

        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, append: new string('y', 60_000)));
        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(document.RelativePath!, version: version, content: new string('z', 200_001)));
    }

    // ---- Secrets -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("append", "Server=db01;Database=X;User Id=sa;Password=Tajna123!;")]
    [InlineData("content", "password: hunter2")]
    [InlineData("tag", "ghp_abcdefghijklmnopqrstuvwxyz0123456789")]
    public async Task A_secret_is_refused_and_the_document_is_not_touched(string where, string text)
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");
        var version = await VersionOf(env, document.RelativePath!);
        var tools = new UpdateDocumentTools(env.Context);

        var ex = await Assert.ThrowsAsync<McpException>(() => where switch
        {
            "append" => tools.UpdateDocument(document.RelativePath!, append: text),
            "content" => tools.UpdateDocument(document.RelativePath!, version: version, content: text),
            _ => tools.UpdateDocument(document.RelativePath!, tags: [text]),
        });

        Assert.Contains("password manager", ex.Message);
        Assert.DoesNotContain("hunter2", ex.Message);
        var saved = await Reload(env, document);
        Assert.Equal("tekst", saved.Content.Trim());
        Assert.Equal(["mcp"], saved.Tags);
        Assert.Empty(Backups(env));
    }

    [Fact]
    public async Task Ordinary_sql_that_mentions_passwords_is_accepted()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");

        var result = Parse(await new UpdateDocumentTools(env.Context).UpdateDocument(
            document.RelativePath!, append: "```sql\nSELECT Ime FROM Korisnici WHERE password IS NULL;\n```"));

        Assert.True(result.GetProperty("updated").GetBoolean());
    }

    // ---- Nothing else is touched -------------------------------------------------------------------------------

    [Fact]
    public async Task Title_folder_file_name_dates_and_all_fields_including_unknown_ones_stay()
    {
        using var env = NewEnvironment();
        var document = new Document { FolderPath = "SQL/MSSQL", Title = "Moj naslov", Content = "prvi", Tags = ["mcp"] };
        document.Fields["projekt"] = "alpha";
        document.Fields["nepoznato"] = new List<object?> { "a", "b" };
        document.Fields["lozinka"] = "SuperTajna123";
        document.Fields["_fields"] = new Dictionary<object, object?> { ["lozinka"] = new Dictionary<object, object?> { ["type"] = "secret" } };
        await env.Repository.SaveAsync(document);
        var before = await Reload(env, document);

        await new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, append: "dopis");

        var after = await Reload(env, document);
        Assert.Equal(before.Title, after.Title);
        Assert.Equal(before.FolderPath, after.FolderPath);
        Assert.Equal(before.FileName, after.FileName);
        Assert.Equal(before.Created, after.Created);
        Assert.Equal("alpha", after.Fields["projekt"]);
        Assert.Equal(["a", "b"], ((IEnumerable<object?>)after.Fields["nepoznato"]!).Select(v => v?.ToString()));
        Assert.Equal("SuperTajna123", after.Fields["lozinka"]); // kept on disk
        Assert.True(after.Fields.ContainsKey("_fields"));
        Assert.Single(Directory.GetFiles(Path.Combine(env.ProjectFolder, "SQL", "MSSQL"), "*.md"));
    }

    [Fact]
    public async Task The_rest_of_the_workspace_and_the_settings_stay_as_they_were()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("", "Upit", "tekst", "mcp");
        Directory.CreateDirectory(Path.Combine(env.Root, "actions", "Posao"));
        File.WriteAllText(Path.Combine(env.Root, "actions", "Posao", "a3f9c2e1.bin"), "binary");
        var settings = File.ReadAllBytes(env.SettingsPath);

        await new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, version: await VersionOf(env, document.RelativePath!), content: "novi");

        Assert.Equal("binary", File.ReadAllText(Path.Combine(env.Root, "actions", "Posao", "a3f9c2e1.bin")));
        Assert.Equal(settings, File.ReadAllBytes(env.SettingsPath));
    }

    // ---- Paths and errors --------------------------------------------------------------------------------------

    [Theory]
    [InlineData("../other/x.md")]
    [InlineData("other/Posao/a3f9c2e1.bin")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("_attachments/x.md")]
    public async Task Unsafe_paths_are_refused(string path)
    {
        using var env = NewEnvironment();

        var ex = await Assert.ThrowsAsync<McpException>(() => new UpdateDocumentTools(env.Context).UpdateDocument(path, append: "x"));

        Assert.Contains("Path is not allowed", ex.Message);
    }

    [Fact]
    public async Task A_document_that_does_not_exist_is_reported()
    {
        using var env = NewEnvironment();

        var ex = await Assert.ThrowsAsync<McpException>(() => new UpdateDocumentTools(env.Context).UpdateDocument("nema.md", append: "x"));

        Assert.Contains("not found", ex.Message);
    }

    [Fact]
    public async Task A_document_that_cannot_be_saved_gives_a_plain_message_and_is_left_as_it_was()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("SQL", "Upit", "tekst", "mcp");
        // The temporary file the save writes to is held open, so the save cannot happen.
        using var hold = new FileStream(Path.Combine(env.ProjectFolder, document.FolderPath, document.FileName + ".tmp"),
            FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        var ex = await Assert.ThrowsAsync<McpException>(() => new UpdateDocumentTools(env.Context).UpdateDocument(document.RelativePath!, append: "dopis"));

        Assert.Contains("file access problem", ex.Message);
        Assert.DoesNotContain(env.Root, ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("tekst", (await Reload(env, document)).Content.Trim());
    }

    [Fact]
    public async Task Answers_and_refusals_never_contain_a_physical_path()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("SQL", "Upit", "tekst", "mcp");
        var other = await env.AddDocumentAsync("SQL", "Tudja", "tekst", "sql");
        var tools = new UpdateDocumentTools(env.Context);
        var texts = new List<string>
        {
            await tools.UpdateDocument(document.RelativePath!, append: "dopis"),
            await tools.UpdateDocument(document.RelativePath!, version: await VersionOf(env, document.RelativePath!), content: "novi"),
        };
        foreach (var call in new Func<Task<string>>[]
                 {
                     () => tools.UpdateDocument(other.RelativePath!, append: "x"),
                     () => tools.UpdateDocument("nema.md", append: "x"),
                     () => tools.UpdateDocument(document.RelativePath!, content: "x"),
                     () => tools.UpdateDocument(env.Root, append: "x"),
                 })
        {
            texts.Add((await Assert.ThrowsAsync<McpException>(call)).Message);
        }

        foreach (var text in texts)
        {
            Assert.DoesNotContain(env.Root, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(env.Root.Replace("\\", "\\\\"), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Path.GetTempPath().TrimEnd('\\'), text, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ---- Record of writes --------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_change_is_recorded_without_the_text_and_a_refusal_leaves_no_record()
    {
        using var env = NewEnvironment();
        var document = await env.AddDocumentAsync("SQL", "Upit", "tekst", "mcp");
        var other = await env.AddDocumentAsync("SQL", "Tudja", "tekst", "sql");
        var tools = new UpdateDocumentTools(env.Context);
        var log = Path.Combine(Path.GetDirectoryName(env.SettingsPath)!, "mcp.log");

        await Assert.ThrowsAsync<McpException>(() => tools.UpdateDocument(other.RelativePath!, append: "x"));
        Assert.False(File.Exists(log));

        await tools.UpdateDocument(document.RelativePath!, append: "vrlo-posebna-recenica-za-zapis");

        var text = File.ReadAllText(log);
        Assert.Contains("update_document", text);
        Assert.Contains("SQL/upit.md", text);
        Assert.DoesNotContain("vrlo-posebna-recenica-za-zapis", text);
        Assert.Single(text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public async Task A_document_created_by_the_assistant_can_be_read_changed_and_found_again()
    {
        using var env = NewEnvironment();
        env.WriteWorkspace(s => { s.McpAllowCreate = true; });
        Directory.CreateDirectory(Path.Combine(env.ProjectFolder, "SQL"));

        var created = Parse(await new CreateDocumentTools(env.Context).CreateDocument("Upit", "SELECT 1", folder: "SQL"));
        var path = created.GetProperty("path").GetString()!;
        var version = Parse(await new DocumentTools(env.Context).GetDocument(path)).GetProperty("version").GetString();
        await new UpdateDocumentTools(env.Context).UpdateDocument(path, version: version, content: "SELECT 2");

        var found = Parse(await new DocumentTools(env.Context).SearchDocuments("SELECT 2"));
        Assert.Equal(1, found.GetProperty("total").GetInt32());
    }

    [Fact]
    public void The_backup_folder_can_be_set_on_the_command_line()
    {
        var options = McpOptions.Parse(["--backups", "D:\\kopije", "--settings", "D:\\s\\settings.json"]);

        Assert.Equal("D:\\kopije", options.EffectiveBackupPath);
        Assert.Equal(Path.Combine("D:\\s", "mcp-backups"), McpOptions.Parse(["--settings", "D:\\s\\settings.json"]).EffectiveBackupPath);
    }
}
