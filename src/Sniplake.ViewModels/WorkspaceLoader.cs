using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels;

/// <summary>
/// Loads the active workspace: reads settings.json, creates the default workspace on first run, makes sure the folder
/// structure exists and returns the paths. It never asks anything; a problem comes back as a <see cref="WorkspaceLoadError"/>.
/// </summary>
public sealed class WorkspaceLoader
{
    private readonly ISettingsService _settings;
    private readonly IRootFolderService _rootFolders;
    private readonly string _defaultFolder;

    public WorkspaceLoader(ISettingsService settings, IRootFolderService rootFolders, string defaultFolder)
    {
        _settings = settings;
        _rootFolders = rootFolders;
        _defaultFolder = defaultFolder;
    }

    /// <summary>True when the person asked (in the welcome dialog) for the example project; it is made once, by the first load, and only when the workspace has no project yet.</summary>
    public bool CreateSampleProject { get; set; }

    public async Task<WorkspaceLoadResult> LoadAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _settings.LoadAsync(cancellationToken);
        WorkspaceCatalog.Normalize(settings);

        var firstRun = settings.RootFolder is null;
        try
        {
            if (firstRun)
            {
                // First run: no questions, the data goes to Documents/Sniplake.
                try
                {
                    await _rootFolders.EnsureStructureAsync(_defaultFolder, cancellationToken);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return new(null, WorkspaceLoadError.DefaultFolderFailed, _defaultFolder);
                }

                settings.Workspaces.Add(new Workspace(WorkspaceCatalog.DefaultName, _defaultFolder));
                WorkspaceCatalog.Activate(settings, WorkspaceCatalog.DefaultName);
            }

            var root = settings.RootFolder!;
            if (!_rootFolders.Exists(root))
            {
                return new(null, WorkspaceLoadError.RootMissing, root);
            }

            await _rootFolders.EnsureStructureAsync(root, cancellationToken);
            var workspace = WorkspaceCatalog.GetActive(settings)!;
            // A workspace from before the marker had an id gets it now; what is already in the file is not changed.
            await WorkspaceMarker.WriteAsync(root, workspace.Id, workspace.Name, replace: false);
            await _settings.SaveAsync(settings, cancellationToken);

            var paths = new RootFolderPaths();
            paths.Set(root);
            paths.Locations.Apply(await WorkspaceMarker.ReadProjectsAsync(root, cancellationToken)); // where the projects are
            var session = new WorkspaceSession(settings, workspace, paths, _settings);
            if (CreateSampleProject)
            {
                CreateSampleProject = false; // once only: a later load (another workspace) never adds it
                await Onboarding.SampleProject.CreateAsync(session, cancellationToken);
            }

            return new(session, WorkspaceLoadError.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(null, WorkspaceLoadError.Failed, ex.Message);
        }
    }
}
