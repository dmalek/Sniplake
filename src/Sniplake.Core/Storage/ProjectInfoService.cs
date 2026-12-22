using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

/// <summary>Reads and writes the properties (<c>.sniplake-project.json</c>) of the projects of the active root folder.</summary>
public sealed class ProjectInfoService
{
    private readonly RootFolderPaths _paths;

    public ProjectInfoService(RootFolderPaths paths)
    {
        _paths = paths;
    }

    /// <summary>The properties of a project; a project without a readable file has its folder name and no description.</summary>
    public async Task<ProjectInfo> GetAsync(string project, CancellationToken cancellationToken = default)
    {
        var info = await ProjectInfoFile.ReadAsync(DataFolderOf(project), cancellationToken);
        return info is null ? new ProjectInfo(project) : info.Name.Trim().Length == 0 ? info with { Name = project } : info;
    }

    /// <summary>
    /// Saves the name and description of an existing project (creates the file for a project that has none). Document kinds
    /// and unknown properties already in the file are kept; kinds change only through <see cref="ProjectKindService"/>.
    /// </summary>
    public async Task SetAsync(string project, ProjectInfo info, CancellationToken cancellationToken = default)
    {
        var folder = DataFolderForWrite(project);
        var existing = await ProjectInfoFile.ReadAsync(folder, cancellationToken);
        var updated = (existing ?? new ProjectInfo(info.Name)) with { Name = info.Name.Trim(), Description = info.Description.Trim() };
        await ProjectInfoFile.WriteAsync(folder, updated, cancellationToken);
    }

    /// <summary>Whether the project keeps a history of its documents (true when the file does not say otherwise).</summary>
    public async Task<bool> IsHistoryEnabledAsync(string project, CancellationToken cancellationToken = default) =>
        (await ProjectInfoFile.ReadAsync(DataFolderOf(project), cancellationToken))?.HistoryEnabled ?? true;

    /// <summary>
    /// Turns the recycle bin and the history of a project on or off (null leaves a switch as it is). Everything else in the
    /// file is kept; what happens to existing versions and bin items is decided by the caller.
    /// </summary>
    public async Task SetFeaturesAsync(
        string project, bool? recycleBin, bool? history, CancellationToken cancellationToken = default)
    {
        var folder = DataFolderForWrite(project);
        var existing = await ProjectInfoFile.ReadAsync(folder, cancellationToken) ?? new ProjectInfo(project);
        await ProjectInfoFile.WriteAsync(
            folder, existing with { RecycleBin = recycleBin ?? existing.RecycleBin, History = history ?? existing.History },
            cancellationToken);
    }

    /// <summary>
    /// Saves which statuses the project uses (Editing and Done are always kept; all on stores nothing). Documents that still have
    /// a status being turned off are the caller's business (see <see cref="ProjectStatuses"/>). Everything else in the file is kept.
    /// </summary>
    public async Task SetStatusesAsync(string project, IEnumerable<DocumentStatus> enabled, CancellationToken cancellationToken = default)
    {
        var folder = DataFolderForWrite(project);
        var existing = await ProjectInfoFile.ReadAsync(folder, cancellationToken) ?? new ProjectInfo(project);
        await ProjectInfoFile.WriteAsync(folder, existing with { Statuses = ProjectStatuses.ToSetting(enabled) }, cancellationToken);
    }

    /// <summary>
    /// What deleting a project takes with it: its documents and folders (hidden ones such as the history and the recycle
    /// bin not counted), the versions in its history and the documents in its recycle bin.
    /// </summary>
    public ProjectContents CountContents(string project)
    {
        var folder = FolderOf(project);
        if (!Directory.Exists(folder))
        {
            return new ProjectContents(0, 0, 0, 0);
        }

        var documents = 0;
        var folders = 0;
        foreach (var entry in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories))
        {
            if (HiddenPaths.IsHidden(Path.GetRelativePath(folder, entry)))
            {
                continue;
            }

            if (Directory.Exists(entry))
            {
                folders++;
            }
            else if (entry.EndsWith(DocumentFileName.Extension, StringComparison.OrdinalIgnoreCase))
            {
                documents++;
            }
        }

        var data = DataFolderOf(project);
        var bin = Path.Combine(data, ProjectRecycleBin.FolderName);
        var inBin = Directory.Exists(bin) ? Directory.EnumerateFiles(bin, "*" + DocumentFileName.Extension).Count() : 0;
        return new ProjectContents(documents, folders, ProjectHistory.CountVersions(data), inBin);
    }

    /// <summary>The number of versions the history of a project holds (all its documents together).</summary>
    public int CountHistoryVersions(string project) => ProjectHistory.CountVersions(DataFolderOf(project));

    /// <summary>Deletes every version in the history of a project.</summary>
    public Task DeleteHistoryAsync(string project, CancellationToken cancellationToken = default) =>
        ProjectHistory.DeleteAllAsync(DataFolderOf(project), cancellationToken);

    /// <summary>Writes the whole file as given (used by <see cref="ProjectKindService"/>).</summary>
    internal Task WriteAsync(string project, ProjectInfo info, CancellationToken cancellationToken = default) =>
        ProjectInfoFile.WriteAsync(DataFolderForWrite(project), info, cancellationToken);

    /// <summary>The data folder, created when it is the one of a project from elsewhere (it is made when first needed, not before).</summary>
    private string DataFolderForWrite(string project)
    {
        var folder = DataFolderOf(project);
        if (_paths.Locations.IsExternal(FolderPathResolver.Normalize(project)))
        {
            Directory.CreateDirectory(folder);
        }

        return folder;
    }

    /// <summary>Where the project's <c>.sniplake-project.json</c>, history and recycle bin are (not its documents).</summary>
    private string DataFolderOf(string project)
    {
        FolderOf(project); // checks the name
        return _paths.Locations.DataFolderOf(FolderPathResolver.Normalize(project));
    }

    private string FolderOf(string project)
    {
        var normalized = FolderPathResolver.Normalize(project);
        if (normalized.Length == 0 || normalized.Contains('/'))
        {
            throw new ArgumentException("A project is a folder of the first level of projects.", nameof(project));
        }

        return _paths.Locations.FolderOf(normalized);
    }
}

/// <summary>What a project holds: see <see cref="ProjectInfoService.CountContents"/>.</summary>
public sealed record ProjectContents(int Documents, int Folders, int HistoryVersions, int BinItems);
