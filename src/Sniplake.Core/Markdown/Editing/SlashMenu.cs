using Sniplake.Core.Search;

namespace Sniplake.Core.Markdown.Editing;

/// <summary>One entry of the slash menu. <see cref="Insert"/> contains <see cref="SlashMenu.CaretMarker"/> where the caret goes (at the end if absent).</summary>
public sealed record SlashItem(string Id, string LabelKey, string Insert, IReadOnlyList<string> Keywords, string? Language = null);

/// <summary>The elements offered after typing "/" at the start of a line, filtered while the user types.</summary>
public static class SlashMenu
{
    public const string CaretMarker = "$|$";

    /// <summary>Items that also add a definition at the end of the text (see <see cref="CompletionApplier.Slash"/>).</summary>
    public const string FootnoteId = "footnote";
    public const string ReferenceLinkId = "reflink";
    public const string ImageId = "image";

    private static readonly SlashItem[] BaseItems =
    [
        new("h1", "slash.heading1", "# ", ["h1", "heading", "title", "naslov"]),
        new("h2", "slash.heading2", "## ", ["h2", "heading", "title", "naslov"]),
        new("h3", "slash.heading3", "### ", ["h3", "heading", "title", "naslov"]),
        new("h4", "slash.heading4", "#### ", ["h4", "heading", "title", "naslov"]),
        new("h5", "slash.heading5", "##### ", ["h5", "heading", "title", "naslov"]),
        new("h6", "slash.heading6", "###### ", ["h6", "heading", "title", "naslov"]),
        new("bullet", "slash.bullet", "- ", ["bullet", "list", "ul", "lista"]),
        new("numbered", "slash.numbered", "1. ", ["numbered", "number", "list", "ol", "lista", "brojevi"]),
        new("task", "slash.task", "- [ ] ", ["task", "todo", "checkbox", "zadatak"]),
        new("code", "slash.code", "```\n" + CaretMarker + "\n```", ["code", "fence", "kod"]),
        new("table", "slash.table", "| " + CaretMarker + " |  |  |\n| --- | --- | --- |\n|  |  |  |\n|  |  |  |", ["table", "tablica"]),
        new("quote", "slash.quote", "> ", ["quote", "blockquote", "citat"]),
        new("divider", "slash.divider", "---\n", ["divider", "rule", "line", "hr", "crta"]),
        new("link", "slash.link", "[" + CaretMarker + "]()", ["link", "url", "poveznica"]),
        new(ImageId, "slash.image", "![" + CaretMarker + "]()", ["image", "img", "picture", "slika"]),
        new(FootnoteId, "slash.footnote", "[^1]", ["footnote", "note", "fusnota"]),
        new(ReferenceLinkId, "slash.referenceLink", "[" + CaretMarker + "][1]", ["reference", "reflink", "link", "poveznica"]),
    ];

    private static readonly SlashItem[] LanguageItems =
    [
        .. CodeLanguages.All.Select(l => new SlashItem("code-" + l, "slash.codeLanguage", "```" + l + "\n" + CaretMarker + "\n```", [l, "code", "kod"], l)),
    ];

    /// <summary>
    /// Items matching <paramref name="query"/> (what was typed after the "/"): keyword prefix matches first, then
    /// keywords that contain it. An empty query returns the basic elements without the per-language code blocks.
    /// </summary>
    public static IReadOnlyList<SlashItem> Filter(string query)
    {
        var q = SearchTextNormalizer.Normalize(query);
        if (q.Length == 0)
        {
            return BaseItems;
        }

        var all = BaseItems.Concat(LanguageItems).ToList();
        var exactLanguage = LanguageItems.Where(i => i.Language == q);
        var prefix = all.Where(i => i.Keywords.Any(k => k.StartsWith(q, StringComparison.Ordinal)));
        var contains = all.Where(i => i.Keywords.Any(k => k.Contains(q, StringComparison.Ordinal)));
        return [.. exactLanguage.Concat(prefix).Concat(contains).Distinct()];
    }

    /// <summary>Splits an <see cref="SlashItem.Insert"/> text into the text to insert and the caret position inside it.</summary>
    public static (string Text, int Caret) ResolveCaret(string insert)
    {
        var index = insert.IndexOf(CaretMarker, StringComparison.Ordinal);
        return index < 0 ? (insert, insert.Length) : (insert.Remove(index, CaretMarker.Length), index);
    }
}
