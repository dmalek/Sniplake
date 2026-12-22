using System.Text.RegularExpressions;

namespace Sniplake.Core.Markdown;

/// <summary>Who a piece of text is attributed to.</summary>
public enum AuthorshipSource
{
    /// <summary>The oldest state the history still has: who wrote it is not known (older versions were pruned or never kept).</summary>
    BeforeHistory,
    User,
    Mcp,
    /// <summary>Changed outside Sniplake and the AI tools.</summary>
    External,
    /// <summary>Text in the editor that is not saved yet.</summary>
    Unsaved,
}

/// <summary>The author of a block and the version that wrote it last.</summary>
/// <param name="Name">The signature (<c>_updatedBy</c>); empty when unknown or not applicable.</param>
/// <param name="VersionId">The version that added or changed the block; null for text that is not in a version.</param>
/// <param name="When">When that version was saved.</param>
public sealed record AuthorshipOwner(AuthorshipSource Source, string Name, string? VersionId, DateTime? When)
{
    /// <summary>The same for everything one author wrote (the colour and the legend go by it); only the user and AI clients have a name.</summary>
    public string AuthorKey => Source is AuthorshipSource.User or AuthorshipSource.Mcp ? Source + ":" + Name : Source.ToString();
}

/// <summary>A piece of the text with the author of its current wording.</summary>
/// <param name="Id">Names the block through the versions (a block that stays keeps it); deleted blocks are anchored by it.</param>
/// <param name="Previous">What the block said before its last change, when it replaced a similar block; null for a new block.</param>
public sealed record AuthorshipBlock(string Text, string Normalized, int Words, AuthorshipOwner Owner, long Id = 0, string? Previous = null);

/// <summary>A block that was deleted: where it stood, who wrote it and who deleted it.</summary>
/// <param name="AnchorId">The block it followed (<see cref="AuthorshipBlock.Id"/>); null when it stood at the start.</param>
public sealed record GhostBlock(string Text, AuthorshipOwner Author, AuthorshipOwner DeletedBy, long? AnchorId);

/// <summary>The blocks of a text with their authors, and the blocks that used to be there.</summary>
public sealed record AuthorshipResult(IReadOnlyList<AuthorshipBlock> Blocks, IReadOnlyList<GhostBlock> Ghosts);

/// <summary>
/// Follows who wrote each block of a document, version by version. The first state gives every block to its author; for each next
/// state the blocks are matched with those of the previous one (longest common subsequence of the normalized texts): a block that
/// is still there keeps its author, a new or changed one belongs to the author of that version. A new state is computed from the
/// previous one only. A block that went without a similar one taking its place is kept as a <see cref="GhostBlock"/>; one that was
/// reworded remembers its earlier wording.
/// </summary>
public static class BlockAuthorshipCalculator
{
    /// <summary>Above this many pairs of blocks the stretch between the unchanged ends is not matched (all of it counts as changed).</summary>
    private const long MaxCells = 4_000_000;

    /// <summary>How many deleted blocks of a document are remembered (the oldest go first).</summary>
    private const int MaxGhosts = 100;

    /// <summary>How alike (share of the same words) an old and a new block must be for the new one to count as the old one reworded.</summary>
    private const double SameBlockSimilarity = 0.3;

    private static long _lastId;

    public static AuthorshipResult Apply(AuthorshipResult? previous, string content, AuthorshipOwner owner)
    {
        var texts = MarkdownBlockSplitter.Split(content);
        var fresh = texts.Select(Normalize).ToList();
        var oldBlocks = previous?.Blocks ?? [];
        var match = Match(oldBlocks.Select(b => b.Normalized).ToList(), fresh); // for each new block the old one it is, or -1

        var blocks = new List<AuthorshipBlock>(texts.Count);
        var newGhosts = new List<GhostBlock>();
        var remap = new Dictionary<long, long?>(); // where the ghosts anchored to a block that is gone are anchored now

        long? anchor = null; // the last block that stayed
        var oldPos = 0;
        var pending = new List<int>(); // new blocks since the last one that stayed
        for (var i = 0; i <= texts.Count; i++)
        {
            var stays = i < texts.Count && match[i] >= 0;
            if (i < texts.Count && !stays)
            {
                pending.Add(i);
                continue;
            }

            var oldEnd = i < texts.Count ? match[i] : oldBlocks.Count;
            Replace(pending, Enumerable.Range(oldPos, oldEnd - oldPos).ToList());
            pending.Clear();
            if (stays)
            {
                var kept = oldBlocks[match[i]] with { Text = texts[i] };
                blocks.Add(kept);
                anchor = kept.Id;
                oldPos = match[i] + 1;
            }
        }

        // The blocks of one stretch of change: the old ones that were reworded are paired with the new ones, the rest of the old ones go.
        void Replace(List<int> newOnes, List<int> oldOnes)
        {
            var paired = new Dictionary<int, int>(); // new index -> old index
            var from = 0;
            foreach (var n in newOnes)
            {
                var best = -1;
                var bestScore = SameBlockSimilarity;
                for (var k = from; k < oldOnes.Count; k++)
                {
                    var score = Similarity(oldBlocks[oldOnes[k]].Normalized, fresh[n]);
                    if (score >= bestScore)
                    {
                        best = k;
                        bestScore = score;
                    }
                }

                if (best >= 0)
                {
                    paired[n] = oldOnes[best];
                    from = best + 1;
                }
            }

            var ids = newOnes.ToDictionary(n => n, _ => Interlocked.Increment(ref _lastId));
            foreach (var o in oldOnes.Where(o => !paired.ContainsValue(o)))
            {
                // A deleted block stood after the reworded block that was before it, else after the block that stayed.
                var behind = paired.Where(pair => pair.Value < o).Select(pair => (long?)ids[pair.Key]).LastOrDefault() ?? anchor;
                newGhosts.Add(new GhostBlock(oldBlocks[o].Text, oldBlocks[o].Owner, owner, behind));
                remap[oldBlocks[o].Id] = behind;
            }

            foreach (var n in newOnes)
            {
                var before = paired.TryGetValue(n, out var o) ? oldBlocks[o] : null;
                if (before is not null)
                {
                    remap[before.Id] = ids[n];
                }

                blocks.Add(new AuthorshipBlock(texts[n], fresh[n], CountWords(texts[n]), owner, ids[n], before?.Text));
            }
        }

        var live = blocks.Select(b => b.Normalized).ToHashSet();
        var ghosts = (previous?.Ghosts ?? [])
            .Select(g => g.AnchorId is { } a && remap.TryGetValue(a, out var moved) ? g with { AnchorId = moved } : g)
            .Concat(newGhosts)
            .Where(g => !live.Contains(Normalize(g.Text))) // text that is back (moved, restored) was not deleted
            .TakeLast(MaxGhosts)
            .ToList();
        return new AuthorshipResult(blocks, ghosts);
    }

    private static double Similarity(string a, string b)
    {
        var first = Words(a);
        var second = Words(b);
        var union = first.Union(second).Count();
        return union == 0 ? 0 : (double)first.Intersect(second).Count() / union;
    }

    private static HashSet<string> Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => w.ToLowerInvariant()).ToHashSet();

    /// <summary>Whitespace is not a change: line ends and the spaces at the end of a line do not count, nor a run of spaces within a line.</summary>
    public static string Normalize(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        return string.Join('\n', lines.Select(line => InnerSpaces.Replace(line, " ").TrimEnd())).Trim();
    }

    private static readonly Regex InnerSpaces = new(@"(?<=\S)[ \t]+", RegexOptions.Compiled);

    private static int CountWords(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private static int[] Match(IReadOnlyList<string> old, IReadOnlyList<string> fresh)
    {
        var match = new int[fresh.Count];
        Array.Fill(match, -1);

        var head = 0;
        while (head < old.Count && head < fresh.Count && old[head] == fresh[head])
        {
            match[head] = head;
            head++;
        }

        var oldEnd = old.Count;
        var freshEnd = fresh.Count;
        while (oldEnd > head && freshEnd > head && old[oldEnd - 1] == fresh[freshEnd - 1])
        {
            oldEnd--;
            freshEnd--;
            match[freshEnd] = oldEnd;
        }

        var n = oldEnd - head;
        var m = freshEnd - head;
        if (n == 0 || m == 0 || (long)n * m > MaxCells)
        {
            return match;
        }

        // lengths[i, j]: the common subsequence of old[head+i..] and fresh[head+j..]
        var lengths = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lengths[i, j] = old[head + i] == fresh[head + j]
                    ? lengths[i + 1, j + 1] + 1
                    : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        int a = 0, b = 0;
        while (a < n && b < m)
        {
            if (old[head + a] == fresh[head + b])
            {
                match[head + b] = head + a;
                a++;
                b++;
            }
            else if (lengths[a + 1, b] >= lengths[a, b + 1])
            {
                a++;
            }
            else
            {
                b++;
            }
        }

        return match;
    }
}
