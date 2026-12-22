using System.ComponentModel;
using ModelContextProtocol.Server;
using Sniplake.Core.Models;
using Sniplake.Core.Settings;

namespace Sniplake.Mcp.Tools;

[McpServerToolType]
public sealed class WorkspaceTools
{
    /// <summary>True once the tools that write documents exist: create_document since MCP3 (update_document follows in MCP4).</summary>
    public const bool WriteToolsAvailable = true;

    private readonly McpContext _context;

    public WorkspaceTools(McpContext context)
    {
        _context = context;
    }

    [McpServerTool(Name = "get_workspace", ReadOnly = true)]
    [Description("Shows the workspace in use, the projects and focus, and what this server is allowed to do. Works even when the server is switched off.")]
    public async Task<string> GetWorkspace(CancellationToken cancellationToken = default)
    {
        var session = await _context.OpenAsync(cancellationToken);
        var workspace = session.Workspace;
        var tag = session.WriteTag;

        var state = new
        {
            enabled = session.Refusal is null,
            workspaceAllowed = session.WorkspaceAllowed,
            createDocuments = Permission(workspace.McpAllowCreate, tag),
            editDocuments = Permission(workspace.McpAllowEdit, tag),
            importDocuments = Permission(workspace.McpAllowImport, tag),
            importExtensions = Sniplake.Core.Import.ImportService.CreateDefault().SupportedExtensions,
            importMaxFileMb = Math.Max(1, (int)(session.Settings.ImportMaxFileBytes / (1024 * 1024))),
            documentTag = tag,
            writeToolsAvailable = WriteToolsAvailable,
        };

        if (session.Refusal is not null)
        {
            return ToolOutput.Json(new { workspace = session.WorkspaceName, state, message = session.Refusal });
        }

        // Projects: the assistant sees only their names. The documents of one project are available when it is in focus.
        var focusedServices = session.TryGetProject();
        int? documents = null;
        List<object>? projectFolders = null;
        string[]? statuses = null;
        List<object>? kinds = null;
        if (focusedServices is not null)
        {
            // Every folder of the project.
            var projectInfo = await focusedServices.ReadProjectInfoAsync(cancellationToken);
            statuses = ProjectStatuses.EnabledOf(projectInfo).Select(DocumentStatusField.Key).ToArray();
            var scope = focusedServices.Narrowing;
            var allFolders = await focusedServices.Folders.ListAsync(cancellationToken);
            // The kinds are the project's own, whatever the focus is narrowed to: documents can be created outside the focus.
            kinds = DocumentKindInput.ListOf(projectInfo);
            projectFolders = allFolders
                .Where(f => McpPathGuard.IsAllowedRelativePath(f) && !McpPathGuard.HasReparsePoint(focusedServices.Resolver.Root, f)
                            && (scope is null || scope.AllowsFolder(f)))
                .Select(f => (object)new { path = f })
                .ToList();
            await focusedServices.EnsureIndexAsync(cancellationToken);
            documents = focusedServices.Index.Documents.Count(n => n.Document.RelativePath is { } path
                                                               && McpPathGuard.IsAllowedRelativePath(path)
                                                               && (scope is null || scope.AllowsDocument(path)));
        }

        var focus = new
        {
            mode = session.Focus.Mode,
            project = session.Focus.Project,
            scope = session.Focus.Scope?.Path,
            scopeKind = session.Focus.Scope is null ? null : FocusKinds.Key(session.Focus.Scope.Kind),
            scopeDocument = session.Focus.Scope?.Describe(),
            documents,
            statuses, // the document statuses the focused project uses; a new document starts with the first
            kinds, // the document kinds the focused project uses (key, label, purpose), defined per project
            folders = projectFolders,
            notice = session.Focus.Notice,
            note = session.Focus.Locked
                ? "The focus is locked in Sniplake; only the user can change it."
                : "No focus is locked: choose the project with focus_project (ask the user if it is unclear).",
        };

        return ToolOutput.Json(new
        {
            workspace = session.WorkspaceName,
            state,
            projects = session.Projects,
            focus,
        });
    }

    private static string Permission(bool allowed, string? tag) =>
        !allowed ? "off" : tag is null ? "off (no tag set)" : "on";
}
