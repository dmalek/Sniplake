using Sniplake.Core.Actions;
using Sniplake.Core.Settings;
using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels;

/// <summary>One loaded workspace: the settings it came from, the workspace itself and the paths of its folders.</summary>
public sealed class WorkspaceSession
{
    public WorkspaceSession(AppSettings settings, Workspace workspace, RootFolderPaths paths, ISettingsService? settingsService = null)
    {
        Settings = settings;
        SettingsService = settingsService;
        Workspace = workspace;
        Paths = paths;

        // The services of this workspace; a reload makes a new session, so they never point at an old folder.
        var assignments = new FolderTemplateAssignments(paths);
        TemplateAssignments = assignments;
        ProjectInfos = new ProjectInfoService(paths);
        FolderInfos = new FolderInfoService(ProjectInfos);
        ProjectFolders = new DocumentFolderService(FolderPathResolver.ForProjects(paths), assignments, FolderInfos);
        var serializer = new DocumentSerializer();
        var author = new CurrentUser();
        author.Apply(settings.Profile);
        Author = author;
        // Versions of the documents are kept for the projects that have history on, as in the WPF app; the saves made here are the person's.
        History = new ProjectHistory(() => paths.Projects, rootIsProject: false, serializer, HistoryAuthorKind.User, locations: paths.Locations);
        ProjectDocuments = new DocumentRepository(FolderPathResolver.ForProjects(paths), serializer, author: author, history: History);

        // What changing content needs: templates, the services that keep the headers right, the recycle bin and the MCP focus.
        Templates = new TemplateService(paths, serializer, assignments);
        Actions = new ActionFileService(paths, serializer);
        var index = new DocumentIndex(ProjectDocuments); // only kept in step by the services; this UI reads from the repositories
        Index = index;
        ProjectDocumentService = new DocumentService(Templates, ProjectDocuments, ProjectFolders, index, projectInfo: ProjectInfos);
        Bin = new ProjectRecycleBin(() => paths.Projects, serializer, locations: paths.Locations);
        Kinds = new ProjectKindService(paths, ProjectInfos);
        Maintenance = new Core.Maintenance.MaintenanceService(Bin, ProjectDocuments, History);
        Authorship = new DocumentAuthorshipReader(History);
        Focus = settingsService is null ? null : new McpProjectFocus(settingsService);
    }

    /// <summary>The index of all documents. The services keep it in step, but it is only filled when read (<c>ReloadAsync</c>): do that before what needs to find documents by their links or folders.</summary>
    /// <summary>Which template each folder uses for its new documents.</summary>
    public FolderTemplateAssignments TemplateAssignments { get; }

    public DocumentIndex Index { get; }

    /// <summary>Who wrote each block of a document, from its versions (the result is kept in memory).</summary>
    public DocumentAuthorshipReader Authorship { get; }

    /// <summary>The versions of the project documents (the same instance the repository records into).</summary>
    public ProjectHistory History { get; }

    public ITemplateService Templates { get; }

    /// <summary>The files of the actions folder, for the Actions page.</summary>
    public ActionFileService Actions { get; }

    /// <summary>The same for the documents of the projects (default status, kind templates).</summary>
    public DocumentService ProjectDocumentService { get; }

    /// <summary>The recycle bin of the projects that have one.</summary>
    public ProjectRecycleBin Bin { get; }

    /// <summary>Removes what the person ticked in the maintenance dialog of a project.</summary>
    public Core.Maintenance.MaintenanceService Maintenance { get; }

    /// <summary>Turns the document kinds of a project on and off (used when a project is created).</summary>
    public ProjectKindService Kinds { get; }

    /// <summary>The MCP focus; renaming or deleting a project (or what is inside it) must tell it. Null when no settings service was given.</summary>
    public McpProjectFocus? Focus { get; }

    public AppSettings Settings { get; }

    /// <summary>The person who signs what this session saves; changing the profile applies to it at once.</summary>
    public CurrentUser Author { get; }

    /// <summary>Where the settings are saved; null when none was given (the settings of this session are then not kept).</summary>
    public ISettingsService? SettingsService { get; }

    public Workspace Workspace { get; }

    public RootFolderPaths Paths { get; }

    /// <summary>The folders of the projects folder (first level = projects).</summary>
    public IDocumentFolderService ProjectFolders { get; }

    public ProjectInfoService ProjectInfos { get; }

    /// <summary>The name, description, icon and colour of the folders inside the projects (kept in the project's <c>.sniplake-project.json</c>).</summary>
    public FolderInfoService FolderInfos { get; }

    /// <summary>The documents of the projects (saving keeps their versions when the project has history on).</summary>
    public IDocumentRepository ProjectDocuments { get; }
}
