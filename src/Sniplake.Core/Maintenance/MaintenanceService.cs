using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Maintenance;

/// <summary>A document the user ticked, with the category and days it was offered under (checked again before it goes).</summary>
public sealed record MaintenanceTarget(string Path, MaintenanceCategoryId Category, int Days);

/// <summary>What a maintenance run did.</summary>
/// <param name="Trashed">Documents moved to the recycle bin.</param>
/// <param name="Deleted">Documents deleted for good (with their versions).</param>
/// <param name="BinDeleted">Items of the recycle bin deleted for good.</param>
/// <param name="Skipped">Documents that no longer qualified (changed or gone since the list was made).</param>
/// <param name="Failed">Documents or items that could not be removed.</param>
public sealed record MaintenanceResult(int Trashed, int Deleted, int BinDeleted, int Skipped, int Failed)
{
    public int Total => Trashed + Deleted + BinDeleted;
}

/// <summary>
/// Removes what the user ticked in the maintenance dialog. Never decides anything itself: before a document goes it is read
/// again and removed only if it still qualifies for the category it was offered under, so a document changed in the meantime stays.
/// The caller reloads the index afterwards and stops the sharing of removed documents.
/// </summary>
public sealed class MaintenanceService
{
    private readonly ProjectRecycleBin _bin;
    private readonly IDocumentRepository _projectRepository;
    private readonly ProjectHistory _history;
    private readonly TimeProvider _timeProvider;

    public MaintenanceService(ProjectRecycleBin bin, IDocumentRepository projectRepository, ProjectHistory history, TimeProvider? timeProvider = null)
    {
        _bin = bin;
        _projectRepository = projectRepository;
        _history = history;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Whether a document of the project goes to the bin when it is removed (false: the project has the bin switched off, so it is deleted for good).</summary>
    public Task<bool> UsesBinAsync(string documentPath, CancellationToken cancellationToken = default) =>
        _bin.IsEnabledAsync(documentPath, cancellationToken);

    /// <summary>Removes the documents (into the bin, or for good) and the chosen items of the bin (always for good).</summary>
    /// <param name="permanent">Delete the documents for good instead of moving them to the bin.</param>
    /// <param name="binIds">Ids of the bin items to delete, offered for <paramref name="project"/> with at least <paramref name="binDays"/> days.</param>
    public async Task<MaintenanceResult> RunAsync(
        string project,
        IReadOnlyList<MaintenanceTarget> documents,
        bool permanent,
        IReadOnlyCollection<string> binIds,
        int binDays,
        CancellationToken cancellationToken = default)
    {
        int trashed = 0, deleted = 0, binDeleted = 0, skipped = 0, failed = 0;
        var now = _timeProvider.GetLocalNow().DateTime;

        foreach (var target in documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var document = await _projectRepository.LoadAsync(target.Path, cancellationToken);
                if (document is null || !MaintenanceCandidates.Qualifies(document, target.Category, target.Days, now))
                {
                    skipped++;
                    continue;
                }

                if (!permanent && await _bin.IsEnabledAsync(target.Path, cancellationToken))
                {
                    await _bin.TrashAsync(target.Path, cancellationToken);
                    trashed++;
                }
                else
                {
                    var id = DocumentId.Get(document);
                    await _projectRepository.DeleteAsync(document, cancellationToken);
                    if (id is not null && _history.ProjectFolderOf(target.Path) is { } folder)
                    {
                        await _history.DeleteVersionsOfAsync(folder, id, cancellationToken);
                    }
                    deleted++;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DocumentFormatException)
            {
                failed++;
            }
        }

        if (binIds.Count > 0)
        {
            var limit = now.AddDays(-Math.Max(0, binDays));
            foreach (var item in await _bin.ListAsync(project, cancellationToken))
            {
                if (!binIds.Contains(item.BinId))
                {
                    continue;
                }

                if (item.DeletedAt is not { } at || at > limit)
                {
                    skipped++;
                    continue;
                }

                try
                {
                    await _bin.DeletePermanentlyAsync(item, cancellationToken);
                    binDeleted++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    failed++;
                }
            }
        }

        return new MaintenanceResult(trashed, deleted, binDeleted, skipped, failed);
    }
}
