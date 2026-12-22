using Sniplake.Core.Markdown;
using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

/// <summary>
/// Works out who wrote each block of a document from the versions in the project's history (see <see cref="BlockAuthorshipCalculator"/>).
/// The result for the newest version is kept in memory, so the next ask costs nothing; when a version was added only the new ones
/// are applied to it. A save that merged into the previous version removes that version, and the result is then computed again.
/// </summary>
public sealed class DocumentAuthorshipReader(ProjectHistory history)
{
    /// <summary>A document older than its oldest version by more than this was created before the history began (or it was pruned).</summary>
    private static readonly TimeSpan UnrecordedGap = TimeSpan.FromDays(1);

    private readonly object _gate = new();
    private readonly Dictionary<string, (string VersionId, AuthorshipResult Result)> _cache = [];

    /// <summary>The blocks of the newest version with their authors, and the blocks deleted on the way; null when the document has no versions.</summary>
    /// <param name="created">When the document was created; used to tell whether the oldest version is the first state.</param>
    public async Task<AuthorshipResult?> ReadAsync(
        string projectFolder, string documentId, DateTime? created, CancellationToken cancellationToken = default)
    {
        var versions = (await history.ListAsync(projectFolder, documentId, cancellationToken)).Reverse().ToList(); // oldest first
        if (versions.Count == 0)
        {
            lock (_gate)
            {
                _cache.Remove(documentId);
            }
            return null;
        }

        var newest = versions[^1].VersionId;
        AuthorshipResult? current = null;
        var from = 0;
        lock (_gate)
        {
            if (_cache.TryGetValue(documentId, out var cached))
            {
                if (cached.VersionId == newest)
                {
                    return cached.Result;
                }

                var known = versions.FindIndex(v => v.VersionId == cached.VersionId);
                if (known >= 0)
                {
                    current = cached.Result;
                    from = known + 1;
                }
            }
        }

        var unrecorded = IsFirstStateUnknown(versions, created);
        for (var i = from; i < versions.Count; i++)
        {
            var version = versions[i];
            Document state;
            try
            {
                state = await history.ReadAsync(version, cancellationToken);
            }
            catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
            {
                continue; // a damaged version is skipped, like in the list
            }

            var owner = current is null && unrecorded
                ? new AuthorshipOwner(AuthorshipSource.BeforeHistory, string.Empty, version.VersionId, version.Updated)
                : new AuthorshipOwner(SourceOf(version.Kind), version.Author, version.VersionId, version.Updated);
            current = BlockAuthorshipCalculator.Apply(current, state.Content, owner);
        }

        if (current is null)
        {
            return null;
        }

        lock (_gate)
        {
            _cache[documentId] = (newest, current);
        }
        return current;
    }

    /// <summary>The oldest version is not the first state of the document when it was pruned, or when what came before was never recorded.</summary>
    private static bool IsFirstStateUnknown(IReadOnlyList<HistoryVersion> oldestFirst, DateTime? created)
    {
        var oldest = oldestFirst[0];
        return oldest.Kind == HistoryAuthorKind.External
               || oldestFirst.Count >= ProjectHistory.MaxVersions
               || (created is { } at && oldest.Updated is { } updated && updated - at > UnrecordedGap);
    }

    private static AuthorshipSource SourceOf(HistoryAuthorKind kind) => kind switch
    {
        HistoryAuthorKind.Mcp => AuthorshipSource.Mcp,
        HistoryAuthorKind.External => AuthorshipSource.External,
        _ => AuthorshipSource.User,
    };
}
