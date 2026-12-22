using Sniplake.Core.Actions;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp;

/// <summary>
/// What the server needs from the root folder of the workspace itself, outside any project: where it is and the templates and the actions.
/// It reaches no document: those are only available through the services of the focused project (<see cref="DocumentServices"/>).
/// </summary>
public sealed class RootServices
{
    public RootServices(string root)
    {
        Root = root;
        _paths = new RootFolderPaths();
        _paths.Set(root);
        Templates = new TemplateService(_paths, new DocumentSerializer(), new FolderTemplateAssignments(_paths));
    }

    private readonly RootFolderPaths _paths;

    public string Root { get; }

    public ITemplateService Templates { get; }

    /// <summary>Reads the actions of <c>actions/</c> (read only; the server never writes them).</summary>
    public Task<ActionFolder> LoadActionsAsync(CancellationToken cancellationToken = default) =>
        ActionCatalog.LoadAsync(_paths, new DocumentSerializer(), cancellationToken);
}
