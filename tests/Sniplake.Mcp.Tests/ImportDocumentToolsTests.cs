using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using Sniplake.Core.Import;
using Sniplake.Mcp.Tools;

namespace Sniplake.Mcp.Tests;

public class ImportDocumentToolsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    private sealed class Fixture : IDisposable
    {
        private readonly string _sources = Path.Combine(Path.GetTempPath(), "SniplakeImportSrc-" + Guid.NewGuid().ToString("N"));

        public Fixture(bool allowImport = true)
        {
            Env = new McpTestEnvironment();
            Env.WriteWorkspace(w =>
            {
                w.McpAllowCreate = true;
                w.McpAllowImport = allowImport;
            });
            Directory.CreateDirectory(_sources);
            Directory.CreateDirectory(Path.Combine(Env.ProjectFolder, "Docs"));
            Env.Context.Author.SetClient("claude-code");
        }

        public McpTestEnvironment Env { get; }

        public string SourceFolder => _sources;

        public ImportDocumentTools Tool => new(Env.Context);

        public string Source(string name, string text)
        {
            var path = Path.Combine(_sources, name);
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return path;
        }

        public static List<ImportFileArgument> Files(params string[] paths) => paths.Select(p => new ImportFileArgument { Path = p }).ToList();

        public void Dispose()
        {
            Env.Dispose();
            Directory.Delete(_sources, recursive: true);
        }
    }

    [Fact]
    public async Task Imports_a_file_with_the_tag_a_createdBy_that_says_import_and_no_text_in_the_answer()
    {
        using var f = new Fixture();
        var text = "# Pravilnik\n\nvrlo tajni tekst pravilnika\n";
        var path = f.Source("pravilnik.md", text);
        var bytes = File.ReadAllBytes(path);

        var json = await f.Tool.ImportItem(Fixture.Files(path), folder: "Docs", complete: true);
        var result = Parse(json);

        Assert.Equal(1, result.GetProperty("imported").GetInt32());
        var file = result.GetProperty("files")[0];
        Assert.True(file.GetProperty("created").GetBoolean());
        Assert.Equal("Docs/pravilnik.md", file.GetProperty("path").GetString());
        Assert.Equal("Pravilnik", file.GetProperty("title").GetString());
        Assert.DoesNotContain("vrlo tajni", json);

        var document = (await f.Env.Repository.LoadAsync("Docs/pravilnik.md"))!;
        Assert.Contains("AI", document.Tags);
        Assert.Equal("claude-code (import)", document.CreatedBy);
        Assert.Contains("vrlo tajni tekst pravilnika", document.Content);
        Assert.Equal(bytes, File.ReadAllBytes(path)); // the source is untouched
    }

    [Fact]
    public async Task The_author_is_back_to_normal_after_the_import()
    {
        using var f = new Fixture();
        await f.Tool.ImportItem(Fixture.Files(f.Source("a.md", "text")), folder: "Docs");

        Assert.Equal("claude-code", f.Env.Context.Author.Name);
    }

    [Fact]
    public async Task Is_refused_while_importing_is_switched_off_which_is_the_default()
    {
        using var f = new Fixture(allowImport: false);
        var path = f.Source("a.md", "text");

        var ex = await Assert.ThrowsAsync<McpException>(() => f.Tool.ImportItem(Fixture.Files(path), folder: "Docs"));

        Assert.Contains("switched off", ex.Message);
        Assert.Empty(Directory.GetFiles(Path.Combine(f.Env.ProjectFolder, "Docs")));
        Assert.False(new Sniplake.Core.Settings.Workspace().McpAllowImport);
        Assert.False(new Sniplake.Core.Settings.Workspace("x", "C:\\x").McpAllowImport);
    }

    [Fact]
    public async Task Needs_an_existing_folder_and_creates_none_but_no_folder_means_the_project_top_level()
    {
        using var f = new Fixture();
        var path = f.Source("a.md", "text");

        await Assert.ThrowsAsync<McpException>(() => f.Tool.ImportItem(Fixture.Files(path), folder: "Nope"));
        await f.Tool.ImportItem(Fixture.Files(path));

        Assert.Single(Directory.GetFiles(f.Env.ProjectFolder, "*.md"));
        Assert.False(Directory.Exists(Path.Combine(f.Env.ProjectFolder, "Nope")));
    }

    [Fact]
    public async Task A_relative_path_a_missing_file_and_an_unsupported_format_fail_one_file_each_and_the_rest_is_imported()
    {
        using var f = new Fixture();
        var good = f.Source("good.md", "# Good\n\ntext");
        var docx = f.Source("x.docx", "not markdown");
        var missing = Path.Combine(f.SourceFolder, "missing.md");

        var result = Parse(await f.Tool.ImportItem(Fixture.Files(good, "relative\\a.md", docx, missing), folder: "Docs"));

        Assert.Equal(1, result.GetProperty("imported").GetInt32());
        Assert.Equal(3, result.GetProperty("failed").GetInt32());
        var files = result.GetProperty("files").EnumerateArray().ToList();
        Assert.True(files[0].GetProperty("created").GetBoolean());
        Assert.Contains("absolute", files[1].GetProperty("error").GetString());
        Assert.Contains("not supported", files[2].GetProperty("error").GetString());
        Assert.Contains("does not exist", files[3].GetProperty("error").GetString());
    }

    [Fact]
    public async Task More_than_twenty_files_are_refused_before_anything_is_imported()
    {
        using var f = new Fixture();
        var paths = Enumerable.Range(0, 21).Select(i => f.Source($"f{i}.md", "text " + i)).ToArray();

        var ex = await Assert.ThrowsAsync<McpException>(() => f.Tool.ImportItem(Fixture.Files(paths), folder: "Docs"));

        Assert.Contains("at most 20", ex.Message);
        Assert.Empty(Directory.GetFiles(Path.Combine(f.Env.ProjectFolder, "Docs")));
    }

    [Fact]
    public async Task The_answer_never_names_the_root_folder_or_the_settings()
    {
        using var f = new Fixture();
        var good = f.Source("good.md", "# Good\n\ntext");
        var missing = Path.Combine(f.SourceFolder, "missing.md");

        var json = await f.Tool.ImportItem(Fixture.Files(good, missing, "rel.md"), folder: "Docs");
        var error = await Assert.ThrowsAsync<McpException>(() => f.Tool.ImportItem(Fixture.Files(good), folder: "Nope"));

        foreach (var text in new[] { json, error.Message })
        {
            Assert.DoesNotContain(f.Env.Root, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("settings.json", text);
            Assert.DoesNotContain(f.SourceFolder, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task A_secret_refuses_that_file_with_the_same_reason_as_create_item()
    {
        using var f = new Fixture();
        var secret = f.Source("secret.md", "# S\n\npassword: hunter2xyz\n");
        var good = f.Source("good.md", "# Good\n\ntext");

        var result = Parse(await f.Tool.ImportItem(Fixture.Files(secret, good), folder: "Docs"));
        var created = await Assert.ThrowsAsync<McpException>(
            () => new CreateDocumentTools(f.Env.Context).CreateDocument("S", "password: hunter2xyz", folder: "Docs"));

        Assert.Equal(created.Message, result.GetProperty("files")[0].GetProperty("error").GetString());
        Assert.True(result.GetProperty("files")[1].GetProperty("created").GetBoolean());
    }

    [Fact]
    public async Task A_structured_template_without_complete_tells_to_repeat_with_complete_true()
    {
        using var f = new Fixture();
        File.WriteAllText(
            Path.Combine(f.Env.Root, "templates", "structured.md"),
            "---\n_name: Structured\n_title: \"{{title}}\"\n_tags: []\n---\n\n# {{title}}\n\n## Goal\n");
        var path = f.Source("a.md", "# A\n\ntext");

        var refused = Parse(await f.Tool.ImportItem(Fixture.Files(path), folder: "Docs", template: "Structured"));
        var accepted = Parse(await f.Tool.ImportItem(Fixture.Files(path), folder: "Docs", template: "Structured", complete: true));

        Assert.Contains("complete=true", refused.GetProperty("files")[0].GetProperty("error").GetString());
        Assert.Contains("import_document", refused.GetProperty("files")[0].GetProperty("error").GetString());
        Assert.True(accepted.GetProperty("files")[0].GetProperty("created").GetBoolean());
    }

    [Fact]
    public async Task A_large_document_is_kept_and_a_second_import_never_replaces_the_first()
    {
        using var f = new Fixture();
        var text = new StringBuilder("# Veliki\n\n");
        for (var i = 0; text.Length < 520_000; i++)
        {
            text.Append($"| č{i} | ćžšđ | {i} |\n");
        }
        var path = f.Source("veliki.md", text.ToString());

        var first = Parse(await f.Tool.ImportItem(Fixture.Files(path), folder: "Docs", complete: true));
        var second = Parse(await f.Tool.ImportItem(Fixture.Files(path), folder: "Docs", complete: true));

        var firstPath = first.GetProperty("files")[0].GetProperty("path").GetString()!;
        var secondPath = second.GetProperty("files")[0].GetProperty("path").GetString()!;
        Assert.NotEqual(firstPath, secondPath);
        var document = (await f.Env.Repository.LoadAsync(firstPath))!;
        Assert.Equal(text.ToString().TrimEnd() + "\n", document.Content.TrimStart('\n'));
    }

    [Fact]
    public async Task The_size_limit_comes_from_the_settings()
    {
        using var f = new Fixture();
        f.Env.WriteSettings(s => s.ImportMaxFileMb = 1);
        var path = f.Source("big.md", new string('x', 1_300_000));

        var result = Parse(await f.Tool.ImportItem(Fixture.Files(path), folder: "Docs"));

        Assert.Contains("limit of 1024 KB", result.GetProperty("files")[0].GetProperty("error").GetString());
    }

    [Fact]
    public async Task Every_file_goes_to_the_import_log_next_to_the_settings_with_its_path_and_the_item_has_none()
    {
        using var f = new Fixture();
        var path = f.Source("logged.md", "# Logged\n\ntext");

        await f.Tool.ImportItem(Fixture.Files(path, Path.Combine(f.SourceFolder, "nope.md")), folder: "Docs");

        var entries = FileImportLog.Read(FileImportLog.PathFor(f.Env.SettingsPath));
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal(ImportInitiator.Mcp, e.Initiator));
        Assert.Contains(entries, e => e.Source == path && e.Item == "Docs/logged.md" && e.Error.Length == 0);
        Assert.Contains(entries, e => e.Error.Length > 0);
        Assert.DoesNotContain(f.SourceFolder, File.ReadAllText(Path.Combine(f.Env.ProjectFolder, "Docs", "logged.md")));
    }

    [Fact]
    public async Task Imports_into_a_folder_of_the_focused_project()
    {
        using var f = new Fixture();
        var path = f.Source("doc.md", "# Doc\n\ntext");

        var result = Parse(await f.Tool.ImportItem(Fixture.Files(path), folder: "Docs", complete: true));

        Assert.Equal("Proj", result.GetProperty("project").GetString());
        Assert.True(result.GetProperty("files")[0].GetProperty("created").GetBoolean());
        Assert.True(File.Exists(Path.Combine(f.Env.ProjectFolder, "Docs", "doc.md")));
    }

    [Fact]
    public async Task Get_workspace_tells_the_permission_the_extensions_and_the_limit()
    {
        using var f = new Fixture();

        var state = Parse(await new WorkspaceTools(f.Env.Context).GetWorkspace()).GetProperty("state");

        Assert.Equal("on", state.GetProperty("importDocuments").GetString());
        Assert.Equal([".htm", ".html", ".md"], state.GetProperty("importExtensions").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(10, state.GetProperty("importMaxFileMb").GetInt32());

        f.Env.WriteWorkspace(w => w.McpAllowImport = false);
        state = Parse(await new WorkspaceTools(f.Env.Context).GetWorkspace()).GetProperty("state");
        Assert.Equal("off", state.GetProperty("importDocuments").GetString());
    }
}
