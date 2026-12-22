using Sniplake.Core.Localization;
using Sniplake.Core.Markdown;

namespace Sniplake.ViewModels.Editor;

/// <summary>What the preview shows of the authors: a mark for every block, and the legend with the share of each author.</summary>
public sealed record AuthorshipPresentation(IReadOnlyList<BlockMark> Marks, IReadOnlyList<AuthorLegendItem> Legend, IReadOnlyList<GhostMark> Ghosts);

/// <summary>
/// Gives each author a colour and a name and turns the authorship of the blocks into marks (the tooltip says who, when, and what
/// the block's version was) and a legend. The user is always blue, a client of the AI tools gets a colour of its own (the same one
/// whenever the same clients wrote), what nobody can be blamed for is grey.
/// </summary>
public static class AuthorshipPresenter
{
    private const string UserColor = "#2f6fde";
    private const string ExternalColor = "#7f8793";
    private const string BeforeHistoryColor = "#b4bac6";
    private const string UnsavedColor = "#e0a800";

    private static readonly string[] AiColors = ["#d9733b", "#1f9d6b", "#9b51e0", "#c2379c", "#0e9aa7", "#b8860b"];

    /// <summary>How much of the earlier wording of a reworded block the tooltip repeats.</summary>
    private const int PreviousLength = 200;

    public static AuthorshipPresentation Present(AuthorshipResult result, IReadOnlyCollection<string>? hidden = null)
    {
        var blocks = result.Blocks;
        var owners = blocks.GroupBy(b => b.Owner.AuthorKey).Select(g => g.First().Owner).ToList();
        var ai = owners.Where(o => o.Source == AuthorshipSource.Mcp).OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        string ColorOf(AuthorshipOwner owner) => owner.Source switch
        {
            AuthorshipSource.User => UserColor,
            AuthorshipSource.Mcp => AiColors[ai.FindIndex(o => o.AuthorKey == owner.AuthorKey) % AiColors.Length],
            AuthorshipSource.External => ExternalColor,
            AuthorshipSource.Unsaved => UnsavedColor,
            _ => BeforeHistoryColor,
        };

        var marks = blocks.Select(b => new BlockMark(ColorOf(b.Owner), Tip(b.Owner) + Previously(b.Previous), b.Owner.AuthorKey, b.Owner.VersionId)).ToList();

        var ghosts = result.Ghosts.Select(g => new GhostMark(
            g.Text,
            g.AnchorId is { } anchor ? blocks.ToList().FindIndex(b => b.Id == anchor) : -1,
            Loc.F("authorship.deletedBy", Tip(g.DeletedBy)) + "\n" + Loc.F("authorship.wroteBy", Label(g.Author)),
            g.DeletedBy.VersionId)).ToList();

        var totalWords = Math.Max(1, blocks.Sum(b => b.Words));
        var legend = owners
            .OrderBy(o => o.Source) // the user first, then the AI tools, then the rest
            .ThenBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(owner =>
            {
                var own = blocks.Where(b => b.Owner.AuthorKey == owner.AuthorKey).ToList();
                var percent = (int)Math.Round(100.0 * own.Sum(b => b.Words) / totalWords);
                return new AuthorLegendItem(owner.AuthorKey, Label(owner), ColorOf(owner), Loc.F("authorship.share", own.Count, percent))
                {
                    IsHidden = hidden?.Contains(owner.AuthorKey) == true,
                };
            })
            .ToList();

        return new AuthorshipPresentation(marks, legend, ghosts);
    }

    public static string Label(AuthorshipOwner owner) => owner.Source switch
    {
        AuthorshipSource.User => Loc.T("history.you"),
        AuthorshipSource.Mcp => owner.Name.Length > 0 ? Loc.F("history.mcpBy", owner.Name) : Loc.T("history.mcp"),
        AuthorshipSource.External => Loc.T("history.external"),
        AuthorshipSource.Unsaved => Loc.T("authorship.unsaved"),
        _ => Loc.T("authorship.beforeHistory"),
    };

    private static string Previously(string? previous)
    {
        if (string.IsNullOrWhiteSpace(previous))
        {
            return string.Empty;
        }

        var text = string.Join(' ', previous.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return "\n" + Loc.F("authorship.previously", text.Length > PreviousLength ? text[..PreviousLength] + "…" : text);
    }

    private static string Tip(AuthorshipOwner owner) =>
        owner.When is { } when ? Label(owner) + " · " + when.ToString("g") : Label(owner);
}
