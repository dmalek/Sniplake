using ModelContextProtocol;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp;

/// <summary>What one tool call sees: the settings as they are right now and, if the server may answer, the services.</summary>
public sealed class McpSession
{
    public McpSession(
        AppSettings settings, Workspace workspace, string workspaceName, string workspaceId, bool workspaceAllowed,
        RootServices? services, string? refusal,
        ProjectFocusState? focus = null, DocumentServices? projectServices = null, IReadOnlyList<string>? projects = null)
    {
        Settings = settings;
        Workspace = workspace;
        WorkspaceName = workspaceName;
        WorkspaceId = workspaceId;
        WorkspaceAllowed = workspaceAllowed;
        Services = services;
        Refusal = refusal;
        Focus = focus ?? ProjectFocusState.None;
        ProjectServices = projectServices;
        Projects = projects ?? [];
    }

    public AppSettings Settings { get; }

    /// <summary>The workspace in use with its MCP permissions (an empty one, everything off, when there is none).</summary>
    public Workspace Workspace { get; }

    public string WorkspaceName { get; }

    /// <summary>Stable id of the workspace (a fixed word when the root came from the command line); used to keep copies apart.</summary>
    public string WorkspaceId { get; }

    /// <summary>Whether the user allowed the MCP server to use this workspace (always true with a root given on the command line).</summary>
    public bool WorkspaceAllowed { get; }

    /// <summary>Null when the server may answer; otherwise the reason, written for the assistant.</summary>
    public string? Refusal { get; }

    /// <summary>The project whose documents the assistant sees (if any) and how it was chosen.</summary>
    public ProjectFocusState Focus { get; }

    /// <summary>Names of the projects of the workspace (only the names: nothing of their documents).</summary>
    public IReadOnlyList<string> Projects { get; }

    private RootServices? Services { get; }

    /// <summary>Services of the focused project; null when no project is in focus.</summary>
    private DocumentServices? ProjectServices { get; }

    /// <summary>The services of the workspace root (its templates); no document is reachable through them.</summary>
    /// <exception cref="McpException">The server is off or has nowhere to read from.</exception>
    public RootServices Require() =>
        Refusal is null && Services is not null ? Services : throw new McpException(Refusal ?? "Sniplake MCP server is not available.");

    /// <summary>The services of the focused project, or null when none is in focus (or the server may not answer).</summary>
    public DocumentServices? TryGetProject() => Refusal is null ? ProjectServices : null;

    /// <summary>The services of the focused project.</summary>
    /// <exception cref="McpException">No project is in focus (the reason is said in the message).</exception>
    public DocumentServices RequireProject()
    {
        Require();
        return ProjectServices ?? throw new McpException(NoProjectMessage());
    }

    /// <summary>The tag of the documents the assistant may create and change; null when none is set.</summary>
    public string? WriteTag => McpSettingsRules.NormalizeTag(Settings.McpDocumentTag);

    private string NoProjectMessage()
    {
        if (Focus.Notice is not null)
        {
            return Focus.Notice;
        }

        return Projects.Count == 0
            ? "There are no projects. Ask the user whether to create one, then use focus_project with create=true (if the user allowed creating)."
            : $"No project is in focus. Ask the user which project the document belongs to (projects: {string.Join(", ", Projects)}), then call focus_project.";
    }
}

/// <summary>
/// Reads the settings on every call, so switching the server on or off or changing the workspace in Sniplake
/// applies at once, and keeps the services of the current root between calls.
/// </summary>
public sealed class McpContext
{
    private readonly McpOptions _options;
    private readonly object _lock = new();
    private RootServices? _services;
    private DocumentServices? _projectServices;

    // The project the assistant chose itself (not locked in Sniplake). Kept in memory only: the server never writes
    // settings.json, so the choice is gone when the client reconnects.
    private string? _freeProject;
    private string? _freeLostNotice;
    private string? _freeRoot;

    public McpContext(McpOptions options)
    {
        _options = options;
        Audit = new McpAuditLog(options.EffectiveLogPath);
        Backups = new DocumentBackup(options.EffectiveBackupPath);
    }

    /// <summary>The client application the documents written by the server are signed with.</summary>
    public McpAuthor Author { get; } = new();

    /// <summary>Copies of documents made before their text is replaced.</summary>
    public DocumentBackup Backups { get; }

    /// <summary>The import log (<c>import.log</c> next to settings.json), shared with the application.</summary>
    public Sniplake.Core.Import.FileImportLog ImportLog => new(Sniplake.Core.Import.FileImportLog.PathFor(_options.SettingsPath));

    /// <summary>Records every document the assistant writes (without its text).</summary>
    public McpAuditLog Audit { get; }

    public async Task<McpSession> OpenAsync(CancellationToken cancellationToken = default)
    {
        var result = await McpSettingsReader.ReadAsync(_options.SettingsPath, cancellationToken);
        var settings = result.Settings;
        Author.SetPerson(settings.Profile?.Name);

        var workspace = WorkspaceCatalog.GetActive(settings);
        var current = workspace ?? new Workspace();
        var root = _options.RootOverride ?? workspace?.Path;
        var name = _options.RootOverride is not null ? "(root override)" : workspace?.Name ?? "(none)";

        // The user decides which workspaces the assistant may use, so switching workspaces in Sniplake never opens another
        // one to it. A root given on the command line is the user's own explicit choice in the client configuration.
        var workspaceId = _options.RootOverride is not null ? "root-override" : workspace?.Id ?? "none";
        var allowed = _options.RootOverride is not null || (workspace is { McpEnabled: true });

        if (result.Error is not null)
        {
            return new McpSession(settings, current, name, workspaceId, allowed, null,
                $"Sniplake MCP server is treated as disabled: {result.Error} Check Sniplake settings.");
        }

        if (string.IsNullOrWhiteSpace(root))
        {
            return new McpSession(settings, current, name, workspaceId, allowed, null,
                "Sniplake has no workspace configured yet. The user must start Sniplake and choose a root folder first.");
        }

        if (!allowed)
        {
            return new McpSession(settings, current, name, workspaceId, allowed, null,
                $"Sniplake MCP server is disabled for workspace '{name}'. The user can enable it in Sniplake settings (MCP server).");
        }

        var fullRoot = Path.GetFullPath(root);
        if (!Directory.Exists(Path.Combine(fullRoot, RootFolderService.ProjectsFolder)))
        {
            return new McpSession(settings, current, name, workspaceId, allowed, null,
                $"The documents folder of workspace '{name}' does not exist. The user must check the workspace in Sniplake.");
        }

        var paths = new RootFolderPaths();
        paths.Set(fullRoot);
        paths.Locations.Apply(await WorkspaceMarker.ReadProjectsAsync(fullRoot, cancellationToken)); // read only
        var projects = McpProjects.List(paths);
        var focus = ResolveFocus(current.McpFocusedProject, current.McpFocusedScope, current.McpFocusedScopeKind, projects, paths);
        var projectServices = focus.Project is { } project ? ProjectServicesFor(paths, project, paths.Locations.External) : null;
        if (projectServices is not null)
        {
            projectServices.Narrowing = focus.Scope; // read again on every call, so a change in Sniplake applies at once
        }

        return new McpSession(
            settings, current, name, workspaceId, allowed, ServicesFor(fullRoot), refusal: null, focus, projectServices, projects);
    }

    /// <summary>Same as <see cref="OpenAsync"/> but fails with the reason when the server may not answer.</summary>
    /// <exception cref="McpException">The server is off or has nowhere to read from.</exception>
    public async Task<RootServices> RequireServicesAsync(CancellationToken cancellationToken = default) =>
        (await OpenAsync(cancellationToken)).Require();

    /// <summary>
    /// The assistant chooses a project (only while the user has not locked the focus). A null or empty name removes the
    /// choice. Returns the state after the change.
    /// </summary>
    /// <exception cref="McpException">The focus is locked, or the project does not exist.</exception>
    public async Task<McpSession> ChooseProjectAsync(string? project, CancellationToken cancellationToken = default)
    {
        var session = await OpenAsync(cancellationToken);
        session.Require();

        if (session.Focus.Locked)
        {
            throw new McpException(
                $"The focus is locked in Sniplake on the project '{session.Focus.Project ?? session.Workspace.McpFocusedProject}' and only the user can change it "
                + "(right-click the project in Sniplake, Set focus… / Remove focus). Do not try to work around it.");
        }

        var wanted = project?.Trim();
        lock (_lock)
        {
            _freeLostNotice = null;
            if (string.IsNullOrEmpty(wanted))
            {
                _freeProject = null;
            }
            else
            {
                var found = session.Projects.FirstOrDefault(p => p.Equals(wanted, StringComparison.CurrentCultureIgnoreCase))
                            ?? throw new McpException(
                                $"There is no project '{wanted}'. Projects: {(session.Projects.Count == 0 ? "(none)" : string.Join(", ", session.Projects))}. "
                                + "Ask the user which one, or whether to create it.");
                _freeProject = found;
            }
        }

        return await OpenAsync(cancellationToken);
    }

    /// <summary>
    /// Makes the project the free focus right after the assistant created it (its folder is already there).
    /// </summary>
    public void SetFreeProject(string project)
    {
        lock (_lock)
        {
            _freeProject = project;
            _freeLostNotice = null;
        }
    }

    /// <summary>
    /// The focus in force: the one locked in Sniplake (it stays locked even when its folder is gone, so the assistant
    /// can never slip into another project), otherwise the one the assistant chose, as long as that project exists.
    /// </summary>
    private ProjectFocusState ResolveFocus(string lockedSetting, string scopeSetting, string scopeKindSetting, IReadOnlyList<string> projects, RootFolderPaths paths)
    {
        var root = paths.Root;
        lock (_lock)
        {
            // Another workspace has other projects: what was chosen in the previous one does not carry over.
            if (_freeRoot is not null && !string.Equals(_freeRoot, root, StringComparison.OrdinalIgnoreCase))
            {
                _freeProject = null;
                _freeLostNotice = null;
            }
            _freeRoot = root;
        }

        var locked = lockedSetting.Trim();
        if (locked.Length > 0)
        {
            var found = projects.FirstOrDefault(p => p.Equals(locked, StringComparison.CurrentCultureIgnoreCase));
            return found is not null
                ? WithScope(found, scopeSetting, scopeKindSetting, paths)
                : new ProjectFocusState(
                    true, null,
                    $"The project '{locked}' that the user locked the MCP focus to no longer exists. The focus is lost: only templates "
                    + "are available and nothing can be saved in projects. You cannot change the focus; tell the user to change it in Sniplake "
                    + "(right-click a project, Set focus…) or to bring the folder back.");
        }

        lock (_lock)
        {
            if (_freeProject is { } chosen)
            {
                var found = projects.FirstOrDefault(p => p.Equals(chosen, StringComparison.CurrentCultureIgnoreCase));
                if (found is not null)
                {
                    return new ProjectFocusState(false, found, null);
                }

                _freeLostNotice =
                    $"The project '{chosen}' that you had in focus no longer exists, so no project is in focus now. "
                    + "Tell the user, then choose an existing project with focus_project or ask which one to use.";
                _freeProject = null;
            }

            return new ProjectFocusState(false, null, _freeLostNotice);
        }
    }

    /// <summary>
    /// The locked project with the narrowing the user set (if any). A narrowing that cannot be used, or whose folder or
    /// document is gone, keeps the assistant inside it all the same: nothing outside is available, and the notice says so.
    /// </summary>
    private static ProjectFocusState WithScope(string project, string scopeSetting, string scopeKindSetting, RootFolderPaths paths)
    {
        FocusScope? scope;
        try
        {
            scope = FocusScope.Parse(scopeSetting, scopeKindSetting);
        }
        catch (McpException)
        {
            return new ProjectFocusState(
                true, null,
                "The narrowed focus the user set is not valid, so no project is available. You cannot change the focus; "
                + "tell the user to set it again in Sniplake (right-click in the tree).");
        }

        if (scope is null)
        {
            return new ProjectFocusState(true, project, null);
        }

        var full = Path.Combine(paths.Locations.FolderIn(paths.Projects, project), scope.Path.Replace('/', Path.DirectorySeparatorChar));
        var exists = scope.Kind switch
        {
            FocusKind.Document => File.Exists(full),
            _ => Directory.Exists(full),
        };
        return new ProjectFocusState(
            true, project,
            exists
                ? null
                : $"The {(scope.IsDocument ? "document" : "folder")} '{scope.Path}' the user narrowed the focus to no longer exists (it may have been renamed, moved or deleted). "
                  + "Nothing else in the project is available. Tell the user to change the focus in Sniplake; do not create it again.",
            scope);
    }


    private RootServices ServicesFor(string root)
    {
        lock (_lock)
        {
            if (_services is null || !string.Equals(_services.Root, root, StringComparison.OrdinalIgnoreCase))
            {
                _services = new RootServices(root);
            }
            return _services;
        }
    }

    private DocumentServices ProjectServicesFor(RootFolderPaths paths, string project, IReadOnlyList<ExternalProject> external)
    {
        var root = paths.Root;
        var folder = paths.Locations.FolderIn(paths.Projects, project);
        lock (_lock)
        {
            if (_projectServices is null
                || !string.Equals(_projectServices.Root, root, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(_projectServices.Project, project, StringComparison.Ordinal)
                || !string.Equals(_projectServices.ProjectFolder, folder, StringComparison.OrdinalIgnoreCase))
            {
                _projectServices = DocumentServices.CreateForProject(root, project, external, Author);
            }
            return _projectServices;
        }
    }
}
