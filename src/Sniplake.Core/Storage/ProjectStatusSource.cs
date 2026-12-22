using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

/// <summary>
/// Answers at once which statuses a project uses, for the lists and menus that need it while they are built. The small
/// <c>.sniplake-project.json</c> is read again only when its last-write time changes, so a change made in the app or by hand is seen.
/// </summary>
public sealed class ProjectStatusSource
{
    private readonly RootFolderPaths _paths;
    private readonly object _gate = new();
    private readonly Dictionary<string, (DateTime Stamp, ProjectInfo? Info)> _cache = new(StringComparer.OrdinalIgnoreCase);

    public ProjectStatusSource(RootFolderPaths paths)
    {
        _paths = paths;
    }

    /// <summary>The project's properties as saved (null when it has no readable file, which means every status is on).</summary>
    public ProjectInfo? InfoOf(string project)
    {
        var folder = _paths.Locations.DataFolderOf(project);
        var file = Path.Combine(folder, ProjectInfoFile.FileName);
        var stamp = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;
        lock (_gate)
        {
            if (_cache.TryGetValue(file, out var entry) && entry.Stamp == stamp)
            {
                return entry.Info;
            }

            var info = ProjectInfoFile.Read(folder);
            _cache[file] = (stamp, info);
            return info;
        }
    }

    /// <summary>The statuses the project uses, in their natural order.</summary>
    public IReadOnlyList<DocumentStatus> EnabledOf(string project) => ProjectStatuses.EnabledOf(InfoOf(project));

    /// <summary>The status a new document of the project starts with.</summary>
    public DocumentStatus DefaultOf(string project) => ProjectStatuses.DefaultOf(InfoOf(project));
}
