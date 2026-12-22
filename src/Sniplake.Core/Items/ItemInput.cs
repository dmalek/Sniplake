using System.Text.RegularExpressions;
using Sniplake.Core.Settings;

namespace Sniplake.Core.Items;

/// <summary>
/// The rules for titles, text and tags of a new item, shared by everything that creates items from outside
/// (MCP tools and import). Refusals are <see cref="ItemRejectedException"/>.
/// </summary>
public static class ItemInput
{
    public const int MaxTitleChars = 200;
    public const int MaxContentChars = 200_000;
    public const int MaxTags = 20;
    public const int MaxTagChars = 100;

    public static string ValidateTitle(string? title)
    {
        var trimmed = title?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > MaxTitleChars || trimmed.Any(char.IsControl))
        {
            throw Invalid($"The title must be one line of 1 to {MaxTitleChars} characters.");
        }
        return trimmed;
    }

    /// <summary>Text for the body of a document: not empty, not too long and, when it replaces the whole body, not shaped like a header.</summary>
    /// <param name="maxChars">The longest text accepted; imported files are limited by their size instead.</param>
    public static void ValidateText(string? text, bool startsTheDocument, int maxChars = MaxContentChars)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw Invalid("The item has no content.");
        }

        if (text.Length > maxChars)
        {
            throw Invalid($"The content is too long (at most {maxChars} characters).");
        }

        // A block of "---" at the start would read as the document's header and could set tags or fields behind the user's back.
        if (startsTheDocument && text.TrimStart().Split('\n', 2)[0].Trim() == "---")
        {
            throw Invalid("The content must not start with a line of three dashes (---): it would be read as the item's header.");
        }
    }

    private static readonly Regex SpacedDocumentLink = new(
        @"(?<=\]\()(?!<)(?<target>[^()\r\n<>]*? [^()\r\n<>]*?\.(?:md|enc)(?:[#?][^()\r\n]*)?)(?=\))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Markdown does not read a link whose target has a space, so <c>[x](Plans/My folder/a.md)</c> would stay plain text.
    /// Spaces in the target of a link to a document file are written as %20 (code blocks and web addresses are left alone).
    /// </summary>
    public static string EncodeLinkSpaces(string text)
    {
        if (!text.Contains(' ') || !text.Contains("](", StringComparison.Ordinal))
        {
            return text;
        }

        var lines = text.Split('\n');
        var inFence = false;
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (!inFence)
            {
                lines[i] = SpacedDocumentLink.Replace(lines[i], m =>
                    m.Value.Contains("://", StringComparison.Ordinal) ? m.Value : m.Value.Replace(" ", "%20", StringComparison.Ordinal));
            }
        }

        return string.Join('\n', lines);
    }

    public static List<string> ValidateTags(IEnumerable<string>? tags)
    {
        var result = new List<string>();
        foreach (var tag in tags ?? [])
        {
            var trimmed = tag?.Trim() ?? string.Empty;
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (trimmed.Length > MaxTagChars || !McpSettingsRules.IsValidTag(trimmed))
            {
                throw Invalid("A tag must be short text without commas or line breaks.");
            }

            if (!result.Contains(trimmed, StringComparer.CurrentCultureIgnoreCase))
            {
                result.Add(trimmed);
            }
        }

        return result.Count <= MaxTags ? result : throw Invalid($"Too many tags (at most {MaxTags}).");
    }

    internal static ItemRejectedException Invalid(string message) => new(ItemRejection.InvalidInput, message);
}
