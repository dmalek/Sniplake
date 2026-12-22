using System.Text.RegularExpressions;
using Sniplake.Core.Items;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Import;

/// <summary>What the pipeline learned from the text of one file: header values, title candidates, body and counts.</summary>
internal sealed class ImportDocument
{
    private static readonly DocumentSerializer Serializer = new();
    private static readonly Regex Heading = new(@"^ {0,3}(#{1,6})[ \t]+\S", RegexOptions.Compiled);
    private static readonly Regex FirstH1 = new(@"^ {0,3}#[ \t]+(?<title>\S.*?)(?:[ \t]+#+)?[ \t]*$", RegexOptions.Compiled);
    private static readonly Regex Link = new(@"(?<image>!?)\[[^\]\r\n]*\]\((?<target>[^)\s<>]+)", RegexOptions.Compiled);

    // The metadata of a document that Sniplake itself keeps; a file cannot set it.
    private static readonly string[] SystemKeys = ["status", "created", "updated", "createdby", "updatedby", "flagged", "location", "id"];

    private ImportDocument(string body, Dictionary<string, object?> header)
    {
        Body = body;
        Header = header;
    }

    /// <summary>The text without its YAML header.</summary>
    public string Body { get; }

    /// <summary>The header values as written (empty when the file has none).</summary>
    public Dictionary<string, object?> Header { get; }

    public string? HeaderTitle =>
        Find("title")?.ToString() is { } title && title.Trim().Length > 0 ? title.Trim() : null;

    public IEnumerable<string> HeaderTags
    {
        get
        {
            return Find("tags") switch
            {
                null => [],
                string text => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                IEnumerable<object?> list => list.Select(t => t?.ToString() ?? string.Empty),
                var other => [other.ToString() ?? string.Empty],
            };
        }
    }

    /// <summary>The first <c># heading</c> outside a code block.</summary>
    public string? FirstHeading
    {
        get
        {
            foreach (var (line, inFence) in Lines(Body))
            {
                if (!inFence && FirstH1.Match(line) is { Success: true } match)
                {
                    return match.Groups["title"].Value.Trim();
                }
            }
            return null;
        }
    }

    public int Headings => Lines(Body).Count(l => !l.InFence && Heading.IsMatch(l.Line));

    /// <exception cref="ImportException">The header is not valid YAML.</exception>
    public static ImportDocument Parse(string markdown)
    {
        try
        {
            var (header, body) = Serializer.ParseRaw(markdown);
            return new ImportDocument(body, header is null ? [] : new Dictionary<string, object?>(header, StringComparer.OrdinalIgnoreCase));
        }
        catch (DocumentFormatException)
        {
            throw new ImportException(
                ImportFailure.InvalidDocument,
                "The file starts with a header (--- lines) that is not valid YAML. Fix or remove it and import again.");
        }
    }

    /// <summary>
    /// What is said about the header values that are not the title and tags: they are not used (the status and the rest of the
    /// metadata are set by Sniplake itself, and no other field is taken over).
    /// </summary>
    public List<string> HeaderWarnings()
    {
        var systemDropped = new List<string>();
        var unknown = new List<string>();
        foreach (var key in Header.Keys)
        {
            if (key.Equals("title", StringComparison.OrdinalIgnoreCase) || key.Equals("tags", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (key.StartsWith('_') || SystemKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                systemDropped.Add(key);
            }
            else
            {
                unknown.Add(key);
            }
        }

        var warnings = new List<string>();
        if (systemDropped.Count > 0)
        {
            warnings.Add($"Header values ignored (Sniplake sets them itself): {string.Join(", ", systemDropped)}.");
        }
        if (unknown.Count > 0)
        {
            warnings.Add($"Header values ignored (only the title and tags are taken over): {string.Join(", ", unknown)}.");
        }
        return warnings;
    }

    /// <summary>
    /// How many relative links and images do not lead to an existing file in the destination folder (the item will not find
    /// them there either). Web addresses, anchors and mail links are not counted.
    /// </summary>
    public int BrokenRelativeLinks(Func<string, bool> exists)
    {
        var broken = 0;
        foreach (var (line, inFence) in Lines(Body))
        {
            if (inFence)
            {
                continue;
            }

            foreach (Match match in Link.Matches(line))
            {
                var target = match.Groups["target"].Value;
                if (target.StartsWith('#') || target.Contains("://", StringComparison.Ordinal)
                    || target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || target.StartsWith('/'))
                {
                    continue;
                }

                var path = Uri.UnescapeDataString(target.Split('#', '?')[0]);
                if (path.Length > 0 && !exists(path))
                {
                    broken++;
                }
            }
        }
        return broken;
    }

    private object? Find(string key) => Header.TryGetValue(key, out var value) ? value : null;

    private static IEnumerable<(string Line, bool InFence)> Lines(string text)
    {
        var inFence = false;
        foreach (var line in text.Split('\n'))
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal) || line.TrimStart().StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                yield return (line, true);
                continue;
            }
            yield return (line, inFence);
        }
    }
}
