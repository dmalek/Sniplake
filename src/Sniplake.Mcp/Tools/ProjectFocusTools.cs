using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp.Tools;

/// <summary>Chooses the project whose documents the assistant works with, unless the user has locked the focus in Sniplake.</summary>
[McpServerToolType]
public sealed class ProjectFocusTools
{
    private const int MaxProjectNameChars = 100;

    private readonly McpContext _context;

    public ProjectFocusTools(McpContext context)
    {
        _context = context;
    }

    [McpServerTool(Name = "focus_project", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Chooses the project whose documents the document tools work with (projects: get_workspace). Forgotten when the connection closes. "
                 + "Fails if the user locked the focus. If unsure which project, ask the user. Omit project to drop the focus.")]
    public async Task<string> FocusProject(
        [Description("Project name as listed by get_workspace.")] string? project = null,
        [Description("Create the project if it does not exist (needs permission to create). Ask the user first.")] bool create = false,
        CancellationToken cancellationToken = default)
    {
        var session = await _context.OpenAsync(cancellationToken);
        session.Require();

        if (session.Focus.Locked)
        {
            // Nothing is created or changed; ChooseProjectAsync refuses with the message for the assistant.
            await _context.ChooseProjectAsync(project, cancellationToken);
        }

        var name = project?.Trim();
        if (create && !string.IsNullOrEmpty(name) && !session.Projects.Contains(name, StringComparer.CurrentCultureIgnoreCase))
        {
            await CreateProjectAsync(session, name, cancellationToken);
        }

        var changed = await _context.ChooseProjectAsync(name, cancellationToken);
        return ToolOutput.Json(new
        {
            focused = changed.Focus.Project is not null,
            project = changed.Focus.Project,
            projects = changed.Projects,
            message = changed.Focus.Project is null
                ? "No project is in focus."
                : $"The project '{changed.Focus.Project}' is in focus: its documents are available to the document tools.",
        });
    }

    private async Task CreateProjectAsync(McpSession session, string name, CancellationToken cancellationToken)
    {
        if (!session.Workspace.McpAllowCreate)
        {
            throw new McpException("Creating projects is switched off. The user can allow creating in Sniplake settings (MCP server).");
        }
        if (name.Length > MaxProjectNameChars || !McpProjects.IsValidName(name))
        {
            throw new McpException("The project name is not valid. Use a plain name without slashes or special characters.");
        }

        var services = session.Require();
        var projectsFolder = Path.Combine(services.Root, RootFolderService.ProjectsFolder);
        Directory.CreateDirectory(projectsFolder);
        if (McpPathGuard.HasReparsePoint(services.Root, RootFolderService.ProjectsFolder))
        {
            throw new McpException("The projects folder cannot be used.");
        }

        try
        {
            var resolver = FolderPathResolver.ForProjects(PathsOf(services.Root));
            await new DocumentFolderService(resolver, new FolderTemplateAssignments(PathsOf(services.Root)))
                .CreateAsync(name, cancellationToken);
        }
        catch (ArgumentException)
        {
            throw new McpException("The project name is not valid. Use a plain name without slashes or special characters.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The message of such an exception names the folder with its full path, which the assistant must never see.
            throw new McpException("The project could not be created (file access problem). Nothing was created.");
        }

        _context.Audit.Write("focus_project", session.WorkspaceName, $"projects/{name}");
    }

    private static RootFolderPaths PathsOf(string root)
    {
        var paths = new RootFolderPaths();
        paths.Set(root);
        return paths;
    }
}
