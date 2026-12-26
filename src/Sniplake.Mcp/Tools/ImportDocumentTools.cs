using System.ComponentModel;
using System.Text.Json.Serialization;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Sniplake.Core.Import;
using Sniplake.Core.Items;
using Sniplake.Core.Models;

namespace Sniplake.Mcp.Tools;

/// <summary>One file of <c>import_document</c>: where it is and the values that are only for it.</summary>
public sealed class ImportFileArgument
{
    [JsonPropertyName("path")]
    [Description("Absolute path of the file on this computer, e.g. C:\\Users\\me\\Documents\\rules.md. Relative paths are refused.")]
    public string? Path { get; set; }

    [JsonPropertyName("title")]
    [Description("Title of this document. Omit to take it from the file: its header (title:), its first # heading or its file name.")]
    public string? Title { get; set; }

    [JsonPropertyName("tags")]
    [Description("Extra tags for this file only (added to the shared ones).")]
    public string[]? Tags { get; set; }
}

[McpServerToolType]
public sealed class ImportDocumentTools
{
    public const int MaxFiles = 20;

    private readonly McpContext _context;

    public ImportDocumentTools(McpContext context)
    {
        _context = context;
    }

    [McpServerTool(Name = "import_document", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Saves ready-made files (Markdown, .md) from this computer as new documents, like create_document does with text: use it for large documents, which you cannot send as text. "
                 + "Write the file with your own file tools first, then give its absolute path. Needs the user's permission for importing in Sniplake settings. "
                 + "Same rules as create_document: made from a template (the folder's default or the one you name), gets the settings' tag, never replaces an existing document, "
                 + "the folder must already exist (create_folder), secrets are refused (that file only), there is no status. "
                 + "A finished document (a regulation, a report) is imported with complete=true: the file is then the whole body; a structured template without it refuses the file. "
                 + "A YAML header at the top of the file may give title and tags (status and other metadata are ignored). "
                 + "The source files are only read, never changed, moved or deleted. Up to 20 files per call; one that fails does not stop the others. "
                 + "The answer lists every file (path of the new document, title, size, warnings or error), never the text of the documents.")]
    public async Task<string> ImportItem(
        [Description("The files to import, each with its absolute path and optionally its own title and tags. At most 20.")] List<ImportFileArgument> files,
        [Description("Existing folder, e.g. SQL/MSSQL. Omit or leave empty to save in the top level (root) of the project. If the user did not say where, ask (list_folders shows the folders; the top level has an empty path).")] string? folder = null,
        [Description("Project documents only: a kind the focused project uses (get_workspace focus.kinds lists them; the key or label works). Written into every document, and the kind's template is used when you name none.")] string? kind = null,
        [Description("Template name or file name (list_templates). Omit for the folder's default.")] string? template = null,
        [Description("true: each file is the complete body of its document and the template only gives its header ({{title}}, {{now}}, {{date}} and {{folder}} are still filled in). Use it for finished documents. Omit for a template that is only {{content}}.")] bool? complete = null,
        [Description("Tags for every file. The access tag from the user's settings is reserved: the server adds it itself.")] string[]? tags = null,
        CancellationToken cancellationToken = default)
    {
        var session = await _context.OpenAsync(cancellationToken);
        var services = session.RequireProject();
        var workspace = session.Workspace;

        var wantedKind = await DocumentKindInput.ParseAsync(session, kind, cancellationToken);

        if (!workspace.McpAllowImport)
        {
            throw new McpException("Importing files is switched off. The user can allow it in Sniplake settings (MCP server).");
        }
        var tag = session.WriteTag
                  ?? throw new McpException("Importing needs a tag, and none is set. The user can set it in Sniplake settings (MCP server).");

        if (files is null || files.Count == 0)
        {
            throw new McpException("Give at least one file: files = [{ \"path\": \"C:\\\\...\\\\file.md\" }].");
        }
        if (files.Count > MaxFiles)
        {
            throw new McpException($"Too many files ({files.Count}); at most {MaxFiles} per call. Import the rest in another call.");
        }
        foreach (var file in files)
        {
            if (string.IsNullOrWhiteSpace(file?.Path))
            {
                throw new McpException("Every file needs a path.");
            }
        }

        var folderPath = await CreateDocumentTools.ResolveDestinationAsync(services, wantedKind, folder, cancellationToken);

        var request = new ImportRequest
        {
            Files = files.Select(f => new ImportFile(
                new FileImportSource(f.Path!.Trim()), f.Title, f.Tags)).ToList(),
            Target = services,
            Folder = folderPath,
            Initiator = ImportInitiator.Mcp,
            Workspace = session.WorkspaceName,
            Template = template,
            Complete = complete,
            Tags = tags ?? [],
            Kind = wantedKind,
            AccessTag = tag,
            MaxFileBytes = session.Settings.ImportMaxFileBytes,
        };

        ImportResult result;
        using (_context.Author.ForImport())
        {
            result = await ImportService.CreateDefault(_context.ImportLog).ImportAsync(request, cancellationToken);
        }

        foreach (var created in result.Files.Where(f => f.Succeeded))
        {
            _context.Audit.Write("import_document", session.WorkspaceName, UpdateDocumentTools.LoggedPath(services, created.Path!));
        }

        return ToolOutput.Json(new
        {
            imported = result.Imported,
            failed = result.Failed,
            project = services.Project,
            folder = folderPath,
            focusDocument = result.Imported > 0 ? CreateDocumentTools.OutsideFocusDocument(services, folderPath) : null,
            files = result.Files.Select(f => new
            {
                source = f.Source,
                created = f.Succeeded,
                path = f.Path,
                kind = f.Succeeded && wantedKind is { } k ? Sniplake.Core.Storage.DocumentKinds.Key(k) : null,
                title = f.Title,
                bytes = f.Bytes,
                headings = f.Succeeded ? f.Headings : (int?)null,
                warnings = f.Warnings.Count == 0 ? null : f.Warnings,
                error = f.Error is null ? null : MessageFor(f),
            }),
        });
    }

    /// <summary>The wording for the assistant: a structured template tells to repeat the call with complete=true.</summary>
    private static string MessageFor(ImportFileResult file) =>
        file.Rejection == ItemRejection.TemplateNeedsComplete
            ? file.Error!.Replace("Write the whole document following its headings and set complete=true",
                  "If the file is the complete document, call import_document again with complete=true")
            : file.Error!;
}
