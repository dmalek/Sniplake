using System.Text;
using Sniplake.Core.Import;
using Sniplake.Core.Items;
using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Tests;

public class ImportServiceTests
{
    private const string TaskTemplate =
        "---\n_name: Task\n_title: \"{{title}}\"\n_tags: []\nowner: ''\nstate: \"{{state:choice[Open, Closed]}}\"\ndue: \"{{due:date}}\"\n---\n\n{{content}}\n";

    private const string StructuredTemplate =
        "---\n_name: Structured\n_title: \"{{title}}\"\n_tags: []\n---\n\n# {{title}}\n\n## Goal\n\n## Steps\n";

    private sealed class Target : IItemTarget, IDisposable
    {
        private readonly TempDirectory _temp = new();
        private readonly TempDirectory _sources = new();

        public Target(bool project = false)
        {
            var paths = new RootFolderPaths();
            paths.Set(_temp.Path);
            Directory.CreateDirectory(paths.Templates);
            Directory.CreateDirectory(TestFolders.DocumentsPath(paths));
            Directory.CreateDirectory(paths.Projects);
            File.WriteAllText(Path.Combine(paths.Templates, "default.md"), RootFolderService.DefaultTemplateText);
            File.WriteAllText(Path.Combine(paths.Templates, "task.md"), TaskTemplate);
            File.WriteAllText(Path.Combine(paths.Templates, "structured.md"), StructuredTemplate);

            var serializer = new DocumentSerializer();
            Project = project ? "Proj" : null;
            if (project)
            {
                Directory.CreateDirectory(Path.Combine(paths.Projects, "Proj", "Docs"));
                Resolver = new FolderPathResolver(() => Path.Combine(paths.Projects, "Proj"), "project");
            }
            else
            {
                Directory.CreateDirectory(Path.Combine(TestFolders.DocumentsPath(paths), "Docs"));
                Resolver = TestFolders.Documents(paths);
            }
            Repository = new DocumentRepository(Resolver, serializer, pathsRelativeToProject: project);
            Index = new DocumentIndex(Repository);
            Templates = new TemplateService(paths, serializer, new FolderTemplateAssignments(paths));
            ProjectInfos = new ProjectInfoService(paths);
            Serializer = serializer;
        }

        public string? Project { get; }

        public FolderPathResolver Resolver { get; }

        public ITemplateService Templates { get; }

        public IDocumentRepository Repository { get; }

        public DocumentIndex Index { get; }

        public ProjectInfoService ProjectInfos { get; }

        public DocumentSerializer Serializer { get; }

        public async Task<ProjectInfo?> ReadProjectInfoAsync(CancellationToken cancellationToken = default) =>
            Project is null ? null : await ProjectInfos.GetAsync(Project, cancellationToken);

        public string TemplateKey(string folder) =>
            Project is null ? folder : folder.Length == 0 ? Project : Project + "/" + folder;

        /// <summary>Writes a file to import (outside the workspace) and returns its absolute path.</summary>
        public string Source(string name, string text, bool bom = false)
        {
            var path = Path.Combine(_sources.Path, name);
            File.WriteAllBytes(path, new UTF8Encoding(bom).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray());
            return path;
        }

        public string SourceFolder => _sources.Path;

        public string FileOf(ImportFileResult result) => Path.Combine(Resolver.ResolveFolder(string.Empty), result.Path!.Replace('/', Path.DirectorySeparatorChar));

        public async Task<Document> ReadAsync(ImportFileResult result)
        {
            Assert.True(result.Succeeded, result.Error);
            return (await Repository.LoadAsync(result.Path!))!;
        }

        public void Dispose()
        {
            _temp.Dispose();
            _sources.Dispose();
        }
    }

    private static ImportRequest Request(Target target, string[] paths, string folder = "Docs", bool? complete = true, string? template = null,
        IReadOnlyList<string>? tags = null, long? max = null, string? accessTag = null) =>
        new()
        {
            Files = paths.Select(p => new ImportFile(new FileImportSource(p))).ToList(),
            Target = target,
            Folder = folder,
            Initiator = ImportInitiator.App,
            Complete = complete,
            Template = template,
            Tags = tags ?? [],
            AccessTag = accessTag,
            MaxFileBytes = max ?? ImportService.DefaultMaxFileBytes,
        };

    private static async Task<ImportFileResult> ImportOneAsync(Target target, string path, bool? complete = true, string? template = null)
    {
        var result = await ImportService.CreateDefault().ImportAsync(Request(target, [path], complete: complete, template: template));
        return Assert.Single(result.Files);
    }

    // ---- Header and title -------------------------------------------------------------------------------------

    [Fact]
    public async Task Header_gives_title_and_tags_and_is_removed_from_the_body()
    {
        using var t = new Target();
        var path = t.Source("a.md", "---\ntitle: From header\ntags: [alfa, beta]\n---\n# Heading\n\nText\n");

        var document = await t.ReadAsync(await ImportOneAsync(t, path));

        Assert.Equal("From header", document.Title);
        Assert.Equal(["alfa", "beta"], document.Tags);
        Assert.DoesNotContain("tags:", document.Content);
        Assert.StartsWith("# Heading", document.Content.TrimStart());
    }

    [Fact]
    public async Task Title_order_is_request_then_header_then_first_heading_then_file_name()
    {
        using var t = new Target();
        var both = t.Source("both.md", "---\ntitle: Header title\n---\n# Heading title\n");
        var heading = t.Source("heading.md", "intro\n\n# Heading title\n\ntext");
        var none = t.Source("Just a name.md", "plain text only");

        var request = new ImportRequest
        {
            Files =
            [
                new ImportFile(new FileImportSource(both), Title: "Given"),
                new ImportFile(new FileImportSource(both)),
                new ImportFile(new FileImportSource(heading)),
                new ImportFile(new FileImportSource(none)),
            ],
            Target = t, Folder = "Docs", Initiator = ImportInitiator.App, Complete = true,
        };
        var result = await ImportService.CreateDefault().ImportAsync(request);

        Assert.Equal(["Given", "Header title", "Heading title", "Just a name"], result.Files.Select(f => f.Title));
    }

    [Fact]
    public async Task A_heading_inside_a_code_block_is_not_the_title()
    {
        using var t = new Target();
        var path = t.Source("code.md", "```\n# not a title\n```\n\ntext");

        Assert.Equal("code", (await ImportOneAsync(t, path)).Title);
    }

    [Fact]
    public async Task System_values_in_the_header_are_ignored_with_a_warning_and_the_item_gets_the_default_status()
    {
        using var t = new Target(project: true);
        var path = t.Source("s.md", "---\ntitle: S\nstatus: done\ncreated: 2020-01-01\ncreatedBy: someone\n---\ntext\n");

        var result = await ImportOneAsync(t, path);
        var document = await t.ReadAsync(result);

        Assert.Contains(result.Warnings, w => w.Contains("status") && w.Contains("createdBy"));
        Assert.Equal(DocumentStatus.Draft, DocumentStatusField.Get(document));
        Assert.NotEqual("someone", document.CreatedBy);
    }

    [Fact]
    public async Task Unknown_header_values_are_a_warning_and_nothing_else()
    {
        using var t = new Target();
        var path = t.Source("u.md", "---\ntitle: U\nauthor: me\n---\ntext\n");

        var result = await ImportOneAsync(t, path);

        Assert.True(result.Succeeded);
        Assert.Contains(result.Warnings, w => w.Contains("author"));
    }

    [Fact]
    public async Task An_invalid_header_refuses_the_file()
    {
        using var t = new Target();
        var path = t.Source("bad.md", "---\ntitle: [oops\n---\ntext\n");

        var result = await ImportOneAsync(t, path);

        Assert.Equal(ImportFailure.InvalidDocument, result.Failure);
    }

    // ---- Tags --------------------------------------------------------------------------------------

    [Fact]
    public async Task Tags_are_the_union_of_shared_file_and_header_tags()
    {
        using var t = new Target();
        var path = t.Source("t.md", "---\ntags: [header, Shared]\n---\ntext\n");
        var request = new ImportRequest
        {
            Files = [new ImportFile(new FileImportSource(path), Tags: ["file"])],
            Target = t, Folder = "Docs", Initiator = ImportInitiator.App, Complete = true, Tags = ["shared"],
        };

        var result = await ImportService.CreateDefault().ImportAsync(request);

        Assert.Equal(["shared", "file", "header"], (await t.ReadAsync(result.Files[0])).Tags);
    }

    // ---- Text ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Bom_is_dropped_and_line_breaks_become_LF()
    {
        using var t = new Target();
        var path = t.Source("w.md", "# W\r\n\r\nline one\r\nline two\r\n", bom: true);

        var document = await t.ReadAsync(await ImportOneAsync(t, path));

        Assert.Equal("W", document.Title);
        Assert.DoesNotContain('\r', document.Content);
        Assert.DoesNotContain('﻿', document.Content);
        Assert.Contains("line one\nline two", document.Content);
    }

    [Fact]
    public async Task An_empty_file_is_refused_like_an_empty_text_is_for_create_item()
    {
        using var t = new Target();
        var path = t.Source("empty.md", "  \n\n");

        var result = await ImportOneAsync(t, path);

        Assert.Equal(ImportFailure.Rejected, result.Failure);
        Assert.Equal("The item has no content.", result.Error);
    }

    [Fact]
    public async Task A_file_that_is_not_utf8_is_refused()
    {
        using var t = new Target();
        var path = Path.Combine(t.SourceFolder, "latin.md");
        File.WriteAllBytes(path, [0x50, 0xE8, 0x72, 0x61, 0xFF]);

        Assert.Equal(ImportFailure.InvalidDocument, (await ImportOneAsync(t, path)).Failure);
    }

    [Fact]
    public async Task A_large_document_with_tables_is_kept_character_for_character()
    {
        using var t = new Target();
        var text = new StringBuilder("# Pravilnik\r\n\r\n");
        var row = 0;
        while (text.Length < 520_000)
        {
            text.Append($"## Članak {row}\r\n\r\n| Šifra | Opis | Iznos |\r\n|---|---|---|\r\n| č{row} | ćžšđ — „tekst” | {row},50 |\r\n\r\n");
            row++;
        }
        var source = text.ToString();
        var path = t.Source("pravilnik.md", source);

        var result = await ImportOneAsync(t, path, complete: true);
        var document = await t.ReadAsync(result);

        var expected = source.Replace("\r\n", "\n").TrimEnd() + "\n";
        Assert.Equal(expected, document.Content.TrimStart('\n'));
        Assert.True(result.Bytes >= 500_000);
        Assert.Equal(row + 1, result.Headings);
    }

    [Fact]
    public async Task Links_with_spaces_are_not_rewritten()
    {
        using var t = new Target();
        var path = t.Source("l.md", "See [x](Some folder/a b.md).\n");

        var document = await t.ReadAsync(await ImportOneAsync(t, path));

        Assert.Contains("[x](Some folder/a b.md)", document.Content);
    }

    [Fact]
    public async Task Relative_links_and_images_that_lead_nowhere_are_a_warning()
    {
        using var t = new Target();
        var path = t.Source("r.md", "![pic](img/a.png) [web](https://x.org) [anchor](#top) [gone](missing.md)\n");

        var result = await ImportOneAsync(t, path);

        Assert.Contains(result.Warnings, w => w.StartsWith("2 relative"));
    }

    [Fact]
    public async Task A_secret_refuses_that_file_and_the_others_are_imported()
    {
        using var t = new Target();
        var good = t.Source("good.md", "# Good\n\ntext\n");
        var secret = t.Source("secret.md", "# Secret\n\npassword: hunter2xyz\n");
        var good2 = t.Source("good2.md", "# Good two\n\ntext\n");

        var result = await ImportService.CreateDefault().ImportAsync(Request(t, [good, secret, good2]));

        Assert.Equal([true, false, true], result.Files.Select(f => f.Succeeded));
        Assert.Equal(ItemRejection.SecretFound, result.Files[1].Rejection);
        Assert.Equal(2, result.Imported);
        Assert.Equal(1, result.Failed);
    }

    // ---- Template and complete ---------------------------------------------------------------------------------

    [Fact]
    public async Task Structured_template_without_complete_is_refused_and_with_complete_gives_the_text()
    {
        using var t = new Target();
        var path = t.Source("p.md", "# Own\n\nown text\n");

        var refused = await ImportOneAsync(t, path, complete: null, template: "Structured");
        var accepted = await ImportOneAsync(t, path, complete: true, template: "Structured");

        Assert.Equal(ItemRejection.TemplateNeedsComplete, refused.Rejection);
        Assert.DoesNotContain("## Goal", (await t.ReadAsync(accepted)).Content);
    }

    [Fact]
    public async Task Unknown_template_refuses_every_file()
    {
        using var t = new Target();
        var a = t.Source("a.md", "a");
        var b = t.Source("b.md", "b");

        var result = await ImportService.CreateDefault().ImportAsync(Request(t, [a, b], template: "Nope"));

        Assert.All(result.Files, f => Assert.Equal(ItemRejection.TemplateNotFound, f.Rejection));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(null, "Task")]
    [InlineData(true, "Task")]
    [InlineData(false, "Task")]
    public async Task An_imported_file_is_the_item_create_item_makes_from_the_same_text(bool? complete, string? template)
    {
        using var t = new Target();
        var text = "# Same\n\nbody with {{placeholder}}\n";
        var path = t.Source("same.md", text);

        var imported = await t.ReadAsync(await ImportOneAsync(t, path, complete, template));
        var created = await ItemCreator.CreateAsync(t, new ItemDraft
        {
            Title = "Same", Content = text, Folder = "Docs", Template = template, Complete = complete, EncodeLinkSpaces = false,
            MaxContentChars = int.MaxValue,
        });

        Assert.Equal(created.Document.Content, imported.Content);
        Assert.Equal(created.Document.Tags, imported.Tags);
        Assert.Equal(created.Document.Fields.Keys.Order(), imported.Fields.Keys.Order());
        Assert.Equal(created.Document.Title, imported.Title);
    }

    // ---- Destination --------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_existing_item_is_never_replaced_the_new_one_gets_another_name()
    {
        using var t = new Target();
        var path = t.Source("dup.md", "# Dup\n\nfirst\n");
        var first = await ImportOneAsync(t, path);
        var before = await File.ReadAllTextAsync(t.FileOf(first));

        File.WriteAllText(path, "# Dup\n\nsecond\n");
        var second = await ImportOneAsync(t, path);

        Assert.True(second.Succeeded);
        Assert.NotEqual(first.Path, second.Path);
        Assert.Equal(before, await File.ReadAllTextAsync(t.FileOf(first)));
    }

    [Fact]
    public async Task A_suggested_title_follows_the_same_order_as_the_import()
    {
        using var t = new Target();
        var service = ImportService.CreateDefault();

        Assert.Equal("Header", service.SuggestTitle(new FileImportSource(t.Source("a.md", "---\ntitle: Header\n---\n# H1\n"))));
        Assert.Equal("H1", service.SuggestTitle(new FileImportSource(t.Source("b.md", "# H1\n"))));
        Assert.Equal("c", service.SuggestTitle(new FileImportSource(t.Source("c.md", "text"))));
        Assert.Equal("gone", service.SuggestTitle(new FileImportSource(Path.Combine(t.SourceFolder, "gone.md"))));
    }

    [Theory]
    [InlineData("Missing")]
    public async Task A_missing_folder_refuses_every_file_and_is_not_created(string folder)
    {
        using var t = new Target();
        var a = t.Source("a.md", "a");
        var b = t.Source("b.md", "b");

        var result = await ImportService.CreateDefault().ImportAsync(Request(t, [a, b], folder));

        Assert.All(result.Files, f => Assert.Equal(ImportFailure.FolderMissing, f.Failure));
        Assert.False(Directory.Exists(Path.Combine(t.Resolver.ResolveFolder(string.Empty), "Missing")));
    }

    [Fact]
    public async Task The_access_tag_is_added_first_and_a_given_one_is_not_doubled()
    {
        using var t = new Target();
        var path = t.Source("x.md", "---\ntags: [ai, other]\n---\ntext\n");

        var result = await ImportService.CreateDefault().ImportAsync(Request(t, [path], accessTag: "ai"));

        Assert.Equal(["ai", "other"], (await t.ReadAsync(result.Files[0])).Tags);
    }

    // ---- Source files ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_source_file_is_not_changed_moved_or_deleted_and_its_path_is_not_on_the_item()
    {
        using var t = new Target();
        var path = t.Source("keep.md", "# Keep\n\ntext\n");
        var bytes = await File.ReadAllBytesAsync(path);
        var written = File.GetLastWriteTimeUtc(path);

        var result = await ImportOneAsync(t, path);

        Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        Assert.DoesNotContain(t.SourceFolder, await File.ReadAllTextAsync(t.FileOf(result)));
    }

    [Fact]
    public async Task A_relative_path_a_missing_file_and_a_folder_are_refused()
    {
        using var t = new Target();
        var folder = Directory.CreateDirectory(Path.Combine(t.SourceFolder, "dir.md")).FullName;

        var relative = await ImportOneAsync(t, "notes\\a.md");
        var missing = await ImportOneAsync(t, Path.Combine(t.SourceFolder, "nope.md"));
        var directory = await ImportOneAsync(t, folder);

        Assert.Equal(ImportFailure.NotAbsolutePath, relative.Failure);
        Assert.Equal(ImportFailure.FileNotFound, missing.Failure);
        Assert.Equal(ImportFailure.NotAFile, directory.Failure);
    }

    [Fact]
    public async Task An_unsupported_extension_is_refused_and_lists_the_supported_ones()
    {
        using var t = new Target();
        var path = t.Source("a.docx", "x");

        var result = await ImportOneAsync(t, path);

        Assert.Equal(ImportFailure.UnsupportedFormat, result.Failure);
        Assert.Contains(".md", result.Error);
    }

    [Fact]
    public async Task A_link_named_md_that_leads_to_another_kind_of_file_is_refused()
    {
        using var t = new Target();
        var real = t.Source("real.txt", "text");
        var link = Path.Combine(t.SourceFolder, "link.md");
        try
        {
            File.CreateSymbolicLink(link, real);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return; // creating a link needs a privilege this machine does not give
        }

        Assert.Equal(ImportFailure.UnsupportedFormat, (await ImportOneAsync(t, link)).Failure);
    }

    [Fact]
    public async Task A_file_over_the_limit_is_refused_and_says_the_limit()
    {
        using var t = new Target();
        var path = t.Source("big.md", new string('x', 4096));

        var result = await ImportService.CreateDefault().ImportAsync(Request(t, [path], max: 1024));

        Assert.Equal(ImportFailure.TooLarge, result.Files[0].Failure);
        Assert.Contains("limit of 1 KB", result.Files[0].Error);
    }

    [Fact]
    public async Task One_bad_file_does_not_stop_the_others_and_results_keep_the_order()
    {
        using var t = new Target();
        var a = t.Source("a.md", "# A\n\ntext");
        var b = Path.Combine(t.SourceFolder, "missing.md");
        var c = t.Source("c.md", "# C\n\ntext");

        var result = await ImportService.CreateDefault().ImportAsync(Request(t, [a, b, c]));

        Assert.Equal(["a.md", "missing.md", "c.md"], result.Files.Select(f => f.Source));
        Assert.Equal([true, false, true], result.Files.Select(f => f.Succeeded));
    }

    // ---- Log and converters -----------------------------------------------------------------------------------------

    private sealed class MemoryLog : IImportLog
    {
        public List<ImportLogEntry> Entries { get; } = [];

        public void Write(ImportLogEntry entry) => Entries.Add(entry);
    }

    [Fact]
    public async Task Every_file_is_logged_with_its_source_path_initiator_and_outcome()
    {
        using var t = new Target();
        var log = new MemoryLog();
        var good = t.Source("good.md", "# Good\n\ntext");
        var missing = Path.Combine(t.SourceFolder, "missing.md");

        var request = Request(t, [good, missing]);
        await ImportService.CreateDefault(log).ImportAsync(new ImportRequest
        {
            Files = request.Files, Target = t, Folder = "Docs", Initiator = ImportInitiator.Mcp, Workspace = "W", Complete = true,
        });

        Assert.Equal(2, log.Entries.Count);
        Assert.All(log.Entries, e => Assert.Equal(ImportInitiator.Mcp, e.Initiator));
        Assert.Equal(good, log.Entries[0].Source);
        Assert.NotEmpty(log.Entries[0].Item);
        Assert.Empty(log.Entries[0].Error);
        Assert.NotEmpty(log.Entries[1].Error);
        Assert.Equal("W", log.Entries[0].Workspace);
    }

    [Fact]
    public async Task The_log_file_reads_back_newest_first_and_filters_by_initiator()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "import.log");
        var log = new FileImportLog(path);
        log.Write(new ImportLogEntry(DateTimeOffset.Now, ImportInitiator.App, "W", "C:\\a.md", 1, "a.md", ""));
        log.Write(new ImportLogEntry(DateTimeOffset.Now, ImportInitiator.Mcp, "W", "C:\\b.md", 2, "", "failed"));

        Assert.Equal(["C:\\b.md", "C:\\a.md"], FileImportLog.Read(path).Select(e => e.Source));
        Assert.Equal(["C:\\b.md"], FileImportLog.Read(path, ImportInitiator.Mcp).Select(e => e.Source));
        Assert.Contains("\"Mcp\"", File.ReadAllText(path));
    }

    private sealed class TextConverter : IImportConverter
    {
        public IReadOnlyCollection<string> Extensions { get; } = [".txt"];

        public bool CanHandle(string extension) => extension.Equals(".txt", StringComparison.OrdinalIgnoreCase);

        public ConvertedDocument Convert(Stream stream)
        {
            using var reader = new StreamReader(stream);
            return new ConvertedDocument("# Converted\n\n" + reader.ReadToEnd(), ["converted from text"]);
        }
    }

    [Fact]
    public async Task A_new_format_needs_only_a_converter_that_is_registered()
    {
        using var t = new Target();
        var path = t.Source("notes.txt", "plain");
        var service = new ImportService(new ImportConverters([new MarkdownPassthroughConverter(), new TextConverter()]));

        var result = await service.ImportAsync(Request(t, [path]));

        Assert.Equal([".md", ".txt"], service.SupportedExtensions);
        Assert.True(result.Files[0].Succeeded);
        Assert.Equal("Converted", result.Files[0].Title);
        Assert.Contains("# Converted", (await t.ReadAsync(result.Files[0])).Content);
    }

    [Fact]
    public void Markdown_and_html_are_supported_by_default()
    {
        Assert.Equal([".htm", ".html", ".md"], ImportService.CreateDefault().SupportedExtensions);
    }
}
