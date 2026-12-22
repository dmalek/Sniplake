using ModelContextProtocol;
using Sniplake.Core.Items;

namespace Sniplake.Mcp.Tools;

/// <summary>
/// The rules for text, titles and tags the assistant sends, shared by the tools that write documents. The rules themselves are
/// in <see cref="ItemInput"/> (Core, shared with import); this turns a refusal into the error the assistant sees.
/// </summary>
public static class DocumentInput
{
    public const int MaxTitleChars = ItemInput.MaxTitleChars;
    public const int MaxContentChars = ItemInput.MaxContentChars;
    public const int MaxTags = ItemInput.MaxTags;
    public const int MaxTagChars = ItemInput.MaxTagChars;

    public static string ValidateTitle(string? title) => Translate(() => ItemInput.ValidateTitle(title));

    public static void ValidateText(string? text, bool startsTheDocument) => Translate(() => ItemInput.ValidateText(text, startsTheDocument));

    public static string EncodeLinkSpaces(string text) => ItemInput.EncodeLinkSpaces(text);

    public static List<string> ValidateTags(string[]? tags) => Translate(() => ItemInput.ValidateTags(tags));

    /// <summary>Runs the rule and turns <see cref="ItemRejectedException"/> into <see cref="McpException"/> with the same message.</summary>
    internal static T Translate<T>(Func<T> rule)
    {
        try
        {
            return rule();
        }
        catch (ItemRejectedException ex)
        {
            throw new McpException(ex.Message);
        }
    }

    internal static void Translate(Action rule) => Translate(() =>
    {
        rule();
        return 0;
    });
}
