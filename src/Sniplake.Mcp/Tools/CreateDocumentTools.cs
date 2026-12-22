using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Sniplake.Core.Items;
using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp.Tools;

[McpServerToolType]
public sealed class CreateDocumentTools
{

    private readonly McpContext _context;

    public CreateDocumentTools(McpContext context)
    {
        _context = context;
    }

    [McpServerTool(Name = "create_document", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Saves a new document in the focused project (an analysis, plan, decision, summary or other working document). "
                 + "Needs the user's permission in Sniplake settings. Made from a template (the folder's default or the one you name), gets the settings' tag, never replaces an existing one. "
                 + "The folder must already exist. If the user named none, ask which folder to use (list_folders). "
                 + "Call get_template first (same kind, folder or template) and read it: if it is structured, write the whole document following it and set complete=true, otherwise your text lands after the empty template. "
                 + "Secrets (passwords, keys, tokens, connection strings with a password) are refused.")]
    public async Task<string> CreateDocument(
        [Description("Title.")] string title,
        [Description("Text: a fenced code block for code, plain text otherwise. Variables are written {{name}}; they stay as written until render_document. "
                     + "Link another document with [Title](path.md), the path relative to the folder of THIS document (same folder: other.md; sibling folder: ../other-folder/other.md), taken from the path field of search_documents/get_document, never invented; spaces in it are written %20. If the template has no {{content}} place, the text goes after its body.")] string content,
        [Description("Existing folder, e.g. SQL/MSSQL. Omit if the user did not say. Project documents need a folder inside the project: never the project itself.")] string? folder = null,
        [Description("Template name or file name (list_templates). Omit for the folder's default.")] string? template = null,
        [Description("Extra tags about the content. The access tag from the user's settings is reserved: the server adds it itself, so never add it (or invent a tag meant to mark AI access); it is ignored if given.")] string[]? tags = null,
        [Description("Project documents only: a kind the focused project uses (get_workspace focus.kinds lists them; the key or label works). Written into the document, and the kind's template is used when you name none. Fails if the project does not use the kind.")] string? kind = null,
        [Description("true: content is the complete body written by you from the template (get_template), not put into its {{content}} place; {{title}}, {{now}}, {{date}} and {{folder}} are still filled in. "
                     + "Use when get_template says structured is true; leave out for a template that is only {{content}} or has a {{content}} place. "
                     + "A structured template without a {{content}} place refuses the call when this is left out; false then appends the text after the empty template.")] bool? complete = null,
        CancellationToken cancellationToken = default)
    {
        var session = await _context.OpenAsync(cancellationToken);
        var services = session.RequireProject();
        var workspace = session.Workspace;

        var wantedKind = await DocumentKindInput.ParseAsync(session, kind, cancellationToken);

        if (!workspace.McpAllowCreate)
        {
            throw new McpException("Creating documents is switched off. The user can allow it in Sniplake settings (MCP server).");
        }
        var tag = session.WriteTag
                  ?? throw new McpException("Creating documents needs a tag, and none is set. The user can set it in Sniplake settings (MCP server).");

        var info = await services.ReadProjectInfoAsync(cancellationToken);
        var folderPath = await ResolveDestinationAsync(services, wantedKind, folder, cancellationToken);
        CreatedItem created;
        try
        {
            created = await ItemCreator.CreateAsync(services, new ItemDraft
            {
                Title = title,
                Content = content,
                Folder = folderPath,
                Kind = wantedKind,
                Template = template,
                Complete = complete,
                Tags = tags ?? [],
                AccessTag = tag,
            }, cancellationToken);
        }
        catch (ItemRejectedException ex) when (ex.Reason == ItemRejection.TemplateNeedsComplete)
        {
            throw new McpException(
                ex.Message[..(ex.Message.IndexOf(" Nothing was saved.", StringComparison.Ordinal))] + " Nothing was saved. "
                + "Call get_template, write the whole document following its headings and call create_document again with complete=true "
                + "(complete=false only appends the text after the empty template).");
        }
        catch (ItemRejectedException ex)
        {
            throw new McpException(ex.Message);
        }

        var document = created.Document;
        var documentTemplate = created.TemplateName;
        _context.Audit.Write("create_document", session.WorkspaceName, UpdateDocumentTools.LoggedPath(services, document.RelativePath!));

        return ToolOutput.Json(new
        {
            created = true,
            path = document.RelativePath,
            project = services.Project,
            folder = document.FolderPath,
            focusDocument = OutsideFocusDocument(services, document.FolderPath),
            kind = DocumentKindInput.KeyOf(document),
            template = documentTemplate,
            tags = document.Tags,
            status = DocumentStatusField.Key(DocumentStatusField.Get(document)),
        });
    }

    /// <summary>
    /// The existing folder a document is created in (create_document and import_document): the folder named, or the one of the narrowed focus.
    /// Folders are never created here.
    /// </summary>
    internal static async Task<string> ResolveDestinationAsync(
        DocumentServices services, DocumentKind? wantedKind, string? folder, CancellationToken cancellationToken)
    {
        if (wantedKind is { } requestedKind)
        {
            DocumentKindInput.RequireEnabled(await services.ReadProjectInfoAsync(cancellationToken), requestedKind);
        }

        folder = ScopeDefaultFolder(services, folder);

        if (McpPathGuard.NormalizeFolderPath(folder).Length == 0)
        {
            throw new McpException(
                $"No folder was given, and a document cannot be created directly in the project '{services.Project}'. "
                + "Ask the user which folder to save in (use list_folders).");
        }

        return await ResolveProjectFolderAsync(services, folder, cancellationToken);
    }

    /// <summary>
    /// With the focus narrowed to a folder, a document without a named folder goes in that folder. Writing a new document
    /// outside the narrowed focus (but inside the project) is allowed by naming a folder there, e.g. reading analyses and
    /// creating a specification; only reading is limited by the focus.
    /// </summary>
    private static string? ScopeDefaultFolder(DocumentServices services, string? folder) =>
        services.Narrowing is not { } scope || scope.IsDocument || !string.IsNullOrWhiteSpace(folder) ? folder : scope.Path;

    /// <summary>
    /// A sentence for the assistant when a new document went outside the narrowed focus (null otherwise): it is allowed, but the document
    /// is not readable through the focus afterwards, so the user should be told where it is.
    /// </summary>
    internal static string? OutsideFocusDocument(DocumentServices services, string folderPath) =>
        services.Narrowing is { } scope && !scope.AllowsFolder(folderPath)
            ? $"Created outside the narrowed focus ('{scope.Path}'), in the folder '{(folderPath.Length == 0 ? "(project top level)" : folderPath)}'. "
              + "It is not readable through the current focus, so tell the user where it is."
            : null;

    /// <summary>
    /// The folder of a project document: inside the focused project, empty meaning the top level of the project.
    /// It must exist and is never created here (use create_folder).
    /// </summary>
    private static async Task<string> ResolveProjectFolderAsync(
        DocumentServices services, string? requested, CancellationToken cancellationToken)
    {
        var folder = McpPathGuard.NormalizeFolderPath(requested);
        if (folder.Length == 0)
        {
            return folder;
        }

        string full;
        try
        {
            full = services.Resolver.ResolveFolder(folder);
        }
        catch (ArgumentException)
        {
            throw new McpException("Path is not allowed. Only folders inside the focused project are available.");
        }

        if (!Directory.Exists(full) || McpPathGuard.HasReparsePoint(services.Resolver.Root, folder))
        {
            var similar = await SimilarFoldersAsync(services, folder, cancellationToken);
            var hint = similar.Count == 0 ? " Use list_folders to see the folders." : $" Similar folders: {string.Join(", ", similar)}.";
            throw new McpException($"The folder '{folder}' does not exist in the project '{services.Project}', and folders are never created here. Use create_folder to add it, or tell the user.{hint}");
        }
        return folder;
    }

    [McpServerTool(Name = "get_template", ReadOnly = true)]
    [Description("Reads a template: its text and structured (true when it is more than just {{content}}). "
                 + "Omit template to get the one create_document would use (same folder, kind). Without a folder this works with no project in focus (the template of the kind, or the default one). "
                 + "If structured, write the whole document following it and save with create_document complete=true; otherwise send only the text.")]
    public async Task<string> GetTemplate(
        [Description("Template name or file name (list_templates). Omit for the one create_document would use.")] string? template = null,
        [Description("Existing folder the document would go in; decides the default template.")] string? folder = null,
        [Description("Project documents only: a kind the focused project uses (get_workspace focus.kinds).")] string? kind = null,
        CancellationToken cancellationToken = default)
    {
        var session = await _context.OpenAsync(cancellationToken);

        // Templates are workspace files, so without a folder nothing needs a project: a named template is read as it is,
        // and otherwise (no project in focus) the template of the kind, or the default one, is returned.
        var hasName = !string.IsNullOrWhiteSpace(template);
        if (string.IsNullOrWhiteSpace(folder) && (hasName && string.IsNullOrWhiteSpace(kind) || !hasName && session.TryGetProject() is null))
        {
            var templates = session.Require().Templates;
            var workspaceKind = await DocumentKindInput.ParseAsync(session, kind, cancellationToken);
            try
            {
                var workspaceTemplate = hasName
                    ? await ItemCreator.FindNamedTemplateAsync(templates, template!, cancellationToken)
                    : await KindTemplateResolver.ResolveAsync(templates, workspaceKind, string.Empty, cancellationToken);
                return TemplateJson(workspaceTemplate);
            }
            catch (ItemRejectedException ex)
            {
                throw new McpException(ex.Message);
            }
        }

        var services = session.RequireProject();
        var wantedKind = await DocumentKindInput.ParseAsync(session, kind, cancellationToken);

        folder = ScopeDefaultFolder(services, folder);
        if (wantedKind is { } requestedKind)
        {
            DocumentKindInput.RequireEnabled(await services.ReadProjectInfoAsync(cancellationToken), requestedKind);
        }

        var folderPath = await ResolveProjectFolderAsync(services, folder, cancellationToken);
        var found = await LoadTemplateAsync(services, template, folderPath, cancellationToken, wantedKind);
        return TemplateJson(found);
    }

    private static string TemplateJson(DocumentTemplate found) => ToolOutput.Json(new
    {
        name = found.Name,
        file = found.FileName,
        structured = found.IsStructured(),
        content = found.Content,
        placeholders = TemplateTools.PlaceholdersUsed(found),
    });

    private static async Task<DocumentTemplate> LoadTemplateAsync(
        DocumentServices services, string? requested, string folder, CancellationToken cancellationToken, DocumentKind? kind = null)
    {
        try
        {
            return await ItemCreator.LoadTemplateAsync(services, requested, folder, cancellationToken, kind);
        }
        catch (ItemRejectedException ex)
        {
            throw new McpException(ex.Message);
        }
    }

    private static async Task<List<string>> SimilarFoldersAsync(DocumentServices services, string wanted, CancellationToken cancellationToken)
    {
        var last = wanted.Split('/')[^1];
        var folders = (await services.Folders.ListAsync(cancellationToken))
            .Where(f => McpPathGuard.IsAllowedRelativePath(f) && !McpPathGuard.HasReparsePoint(services.Resolver.Root, f));

        return folders
            .Select(f => (Folder: f, Distance: Distance(f.Split('/')[^1], last)))
            .Where(x => x.Distance <= Math.Max(2, last.Length / 3)
                        || x.Folder.Contains(wanted, StringComparison.OrdinalIgnoreCase)
                        || wanted.Contains(x.Folder, StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.Distance)
            .Take(5)
            .Select(x => x.Folder)
            .ToList();
    }

    // Edit distance, case-insensitive: "planvi" is close to "planovi".
    private static int Distance(string a, string b)
    {
        a = a.ToLowerInvariant();
        b = b.ToLowerInvariant();
        var previous = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var current = new int[b.Length + 1];
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }
            previous = current;
        }
        return previous[b.Length];
    }
}
