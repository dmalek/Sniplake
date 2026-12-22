using System.Text.RegularExpressions;

namespace Sniplake.Core.Models;

/// <summary>
/// Finds and fills <c>{{name}}</c> placeholders in document text. A name starts with a letter or underscore and
/// continues with letters, digits, underscores or hyphens; anything else in double braces (e.g. <c>{{ 1 + 1 }}</c>) is left alone.
/// </summary>
public static partial class TextPlaceholders
{
    [GeneratedRegex(@"\{\{\s*([\p{L}_][\p{L}\p{N}_\-]*)\s*\}\}")]
    private static partial Regex PlaceholderPattern();

    /// <summary>The distinct placeholder names, in order of first appearance.</summary>
    public static IReadOnlyList<string> Extract(string text)
    {
        var names = new List<string>();
        foreach (Match match in PlaceholderPattern().Matches(text))
        {
            var name = match.Groups[1].Value;
            if (!names.Contains(name, StringComparer.Ordinal))
            {
                names.Add(name);
            }
        }
        return names;
    }

    /// <summary>Replaces every placeholder with its value; one without a value stays as written.</summary>
    public static string Apply(string text, IReadOnlyDictionary<string, string> values) =>
        PlaceholderPattern().Replace(text, match =>
            values.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value);
}
