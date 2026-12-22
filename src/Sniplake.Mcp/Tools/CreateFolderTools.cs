using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp.Tools;

/// <summary>Adds folders. It only adds: nothing is renamed, moved, replaced or deleted.</summary>
[McpServerToolType]
public sealed class CreateFolderTools
{
    private const int MaxFolderDepth = 6;
    private const int MaxFolderPathChars = 200;

    private readonly McpContext _context;

    public CreateFolderTools(McpContext context)
    {
        _context = context;
    }

    [McpServerTool(Name = "create_folder", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Creates a folder (missing parents too) inside the focused project. "
                 + "Needs the user's permission to create. Fails if it exists (list_folders first). New projects: focus_project with create=true.")]
    public async Task<string> CreateFolder(
        [Description("Path of the new folder, e.g. SQL/Reports, using / between levels.")] string folder,
        CancellationToken cancellationToken = default)
    {
        var session = await _context.OpenAsync(cancellationToken);
        var services = session.RequireProject();
        if (!session.Workspace.McpAllowCreate)
        {
            throw new McpException("Creating folders is switched off. The user can allow it in Sniplake settings (MCP server).");
        }

        var normalized = McpPathGuard.NormalizeFolderPath(folder);
        if (normalized.Length == 0)
        {
            throw new McpException("The folder needs a name.");
        }
        if (normalized.Length > MaxFolderPathChars || normalized.Split('/').Length > MaxFolderDepth)
        {
            throw new McpException($"The folder path is too long (at most {MaxFolderPathChars} characters and {MaxFolderDepth} levels).");
        }

        const string notAllowed = "Path is not allowed. Only folders inside the focused project are available.";
        string full;
        try
        {
            full = services.Resolver.ResolveFolder(normalized);
        }
        catch (ArgumentException)
        {
            throw new McpException(notAllowed);
        }

        // A symbolic link on the way (an existing parent) would let the new folder land outside the library.
        if (McpPathGuard.HasReparsePoint(services.Resolver.Root, normalized))
        {
            throw new McpException(notAllowed);
        }
        if (Directory.Exists(full))
        {
            throw new McpException($"The folder '{normalized}' already exists.");
        }

        try
        {
            await services.Folders.CreateAsync(normalized, cancellationToken);
        }
        catch (ArgumentException)
        {
            throw new McpException("The folder name is not valid. Use plain names without special characters.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The message of such an exception names the folder with its full path, which the assistant must never see.
            throw new McpException("The folder could not be created (file access problem). Nothing was created.");
        }

        _context.Audit.Write("create_folder", session.WorkspaceName, UpdateDocumentTools.LoggedPath(services, normalized));
        return ToolOutput.Json(new { created = true, folder = normalized, project = services.Project });
    }
}
