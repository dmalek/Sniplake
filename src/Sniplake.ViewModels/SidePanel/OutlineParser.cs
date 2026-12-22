namespace Sniplake.ViewModels.SidePanel;

public sealed record OutlineItem(int Level, string Text, int Line)
{
    /// <summary>How deep the heading is below the highest level used in the text (a text that starts at ## has no indent at ##).</summary>
    public int Depth { get; init; }

    /// <summary>Indent for the depth, so the list shows the nesting.</summary>
    public double Indent => Depth * 14;
}

/// <summary>Finds the headings (<c>#</c> to <c>######</c>) of a Markdown text; lines inside a fenced code block are not headings.</summary>
public static class OutlineParser
{
    public static IReadOnlyList<OutlineItem> Parse(string text)
    {
        var items = new List<OutlineItem>();
        string? fence = null;
        var lineNumber = 0;
        foreach (var raw in text.Split('\n'))
        {
            lineNumber++;
            var line = raw.TrimEnd('\r').TrimStart();

            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                var marker = line[..3];
                fence = fence is null ? marker : fence == marker ? null : fence;
                continue;
            }

            if (fence is not null || !line.StartsWith('#'))
            {
                continue;
            }

            var level = line.TakeWhile(c => c == '#').Count();
            if (level is < 1 or > 6 || line.Length <= level || line[level] != ' ')
            {
                continue;
            }

            var heading = line[level..].Trim().TrimEnd('#').Trim();
            if (heading.Length > 0)
            {
                items.Add(new OutlineItem(level, heading, lineNumber));
            }
        }

        var top = items.Count > 0 ? items.Min(item => item.Level) : 0;
        return items.Select(item => item with { Depth = item.Level - top }).ToList();
    }
}
