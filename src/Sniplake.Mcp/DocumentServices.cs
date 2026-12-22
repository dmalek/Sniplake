using Sniplake.Core.Items;
using Sniplake.Core.Models;
using Sniplake.Core.Search;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp;

/// <summary>
/// The Sniplake.Core services for one project, put together the same way the app does it: they work on that one project
/// folder only, so nothing outside the focused project can be reached.
/// </summary>
public sealed class DocumentServices : IItemTarget
{
    private static readonly TimeSpan IndexMaxAge = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim _indexGate = new(1, 1);
    private DateTime _indexLoadedAtUtc = DateTime.MinValue;

    private DocumentServices(string root, string project, IEnumerable<ExternalProject>? external, IDocumentAuthor? author)
    {
        Root = root;
        Project = project;
        var paths = new RootFolderPaths();
        paths.Set(root);
        paths.Locations.Set(external);
        var projectFolder = paths.Locations.FolderIn(paths.Projects, project);
        ProjectFolder = projectFolder;

        var serializer = new DocumentSerializer();
        Serializer = serializer;
        Resolver = new FolderPathResolver(() => projectFolder, "project");
        // A project keeps versions of what the server writes, always as separate versions marked as MCP's.
        var history = new ProjectHistory(
            () => projectFolder, rootIsProject: true, serializer, HistoryAuthorKind.Mcp,
            dataFolder: paths.Locations.DataFolderIn(paths.Projects, project));
        Repository = new DocumentRepository(Resolver, serializer, author: author, history: history,
            pathsRelativeToProject: true);
        Index = new DocumentIndex(Repository);
        Search = new AdvancedSearchService(Index);

        var assignments = new FolderTemplateAssignments(paths);
        Templates = new TemplateService(paths, serializer, assignments);
        Folders = new DocumentFolderService(Resolver, assignments);
        _projectInfo = new ProjectInfoService(paths);
    }

    private readonly ProjectInfoService _projectInfo;

    /// <summary>
    /// The properties of the project (its document kinds), read from its <c>.sniplake-project.json</c>; 
    /// Read only: the server never writes the file.
    /// </summary>
    public async Task<ProjectInfo?> ReadProjectInfoAsync(CancellationToken cancellationToken = default) =>
        await _projectInfo.GetAsync(Project, cancellationToken);

    public string Root { get; }

    /// <summary>Full path of the project folder (never sent to the assistant).</summary>
    internal string ProjectFolder { get; }

    /// <summary>Name of the project these services are limited to.</summary>
    public string Project { get; }

    /// <summary>
    /// The narrowing of the project focus the user set in Sniplake, or null. Set from the settings on every tool call
    /// (<see cref="McpContext.OpenAsync"/>); the tools that open or list documents and folders keep inside it.
    /// </summary>
    public FocusScope? Narrowing { get; set; }

    public FolderPathResolver Resolver { get; }

    public IDocumentRepository Repository { get; }

    public DocumentIndex Index { get; }

    public AdvancedSearchService Search { get; }

    public ITemplateService Templates { get; }

    public IDocumentFolderService Folders { get; }

    public DocumentSerializer Serializer { get; }

    /// <summary>Services for one project: paths are relative to the project folder, nothing outside it is reachable.</summary>
    public static DocumentServices CreateForProject(
        string root, string project, IEnumerable<ExternalProject>? external = null, IDocumentAuthor? author = null) =>
        new(root, project, external, author);

    /// <summary>
    /// The key under which the default template of a folder is stored: for a project the folder is
    /// below the project (the app stores "CRM/Plans" for the folder "Plans" of the project "CRM").
    /// </summary>
    public string TemplateKey(string folder) =>
        folder.Length == 0 ? Project : Project + "/" + folder;

    /// <summary>Loads the index on first use and reloads it when it is a few seconds old (changes made by the app or by hand).</summary>
    public async Task EnsureIndexAsync(CancellationToken cancellationToken = default)
    {
        await _indexGate.WaitAsync(cancellationToken);
        try
        {
            if (DateTime.UtcNow - _indexLoadedAtUtc > IndexMaxAge)
            {
                await Index.ReloadAsync(cancellationToken);
                _indexLoadedAtUtc = DateTime.UtcNow;
            }
        }
        finally
        {
            _indexGate.Release();
        }
    }
}
