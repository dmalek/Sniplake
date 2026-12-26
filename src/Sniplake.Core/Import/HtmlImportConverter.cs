using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace Sniplake.Core.Import;

/// <summary>
/// An <c>.html</c> / <c>.htm</c> file as Markdown. The same conversion is used for HTML pasted from the clipboard
/// (<see cref="ConvertHtml"/>). Only the visible text and its structure are kept (headings, paragraphs, lists, quotes, code,
/// tables, links, images); scripts, styles and embedded content are dropped and never run.
/// </summary>
public sealed partial class HtmlImportConverter : IImportConverter
{
    private static readonly string[] Handled = [".html", ".htm"];

    public IReadOnlyCollection<string> Extensions => Handled;

    public bool CanHandle(string extension) => Handled.Contains(extension, StringComparer.OrdinalIgnoreCase);

    public ConvertedDocument Convert(Stream stream)
    {
        var document = new HtmlDocument();
        try
        {
            document.Load(stream, detectEncodingFromByteOrderMarks: true);
        }
        catch (IOException)
        {
            throw new ImportException(ImportFailure.ReadFailed, "The file could not be read.");
        }

        if (document.Text.Contains('\0'))
        {
            throw new ImportException(ImportFailure.InvalidDocument, "The file is not a text document.");
        }

        return new HtmlToMarkdown().Convert(document);
    }

    /// <summary>
    /// Converts an HTML string (a page, or the fragment the clipboard holds). The clipboard's own header
    /// (<c>Version:0.9 StartHTML...</c>) is dropped: only what lies between the fragment markers is converted.
    /// </summary>
    public static ConvertedDocument ConvertHtml(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(ClipboardFragment(html));
        return new HtmlToMarkdown().Convert(document);
    }

    /// <summary>
    /// Whether the HTML has structure worth converting (headings, lists, tables, links, emphasis, code...). Text copied from a code
    /// editor arrives as HTML made only of styled <c>div</c>s and <c>span</c>s: that is better pasted as the plain text it also carries.
    /// </summary>
    public static bool HasStructure(string html) => StructureTag().IsMatch(ClipboardFragment(html));

    [GeneratedRegex(@"<(h[1-6]|ul|ol|li|table|blockquote|pre|a|strong|b|em|i|img|code|del|s)[\s>/]", RegexOptions.IgnoreCase)]
    private static partial Regex StructureTag();

    private static string ClipboardFragment(string html)
    {
        const string start = "<!--StartFragment-->";
        const string end = "<!--EndFragment-->";
        var from = html.IndexOf(start, StringComparison.Ordinal);
        if (from < 0)
        {
            return html;
        }

        from += start.Length;
        var to = html.IndexOf(end, from, StringComparison.Ordinal);
        return to < 0 ? html[from..] : html[from..to];
    }

    private sealed partial class HtmlToMarkdown
    {
        private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase)
        {
            "head", "script", "style", "noscript", "template", "title", "meta", "link",
            "iframe", "object", "embed", "svg", "canvas", "video", "audio", "map",
            "input", "select", "textarea", "button",
        };

        private static readonly HashSet<string> Embedded = new(StringComparer.OrdinalIgnoreCase)
        {
            "iframe", "object", "embed", "svg", "canvas", "video", "audio",
        };

        private static readonly HashSet<string> Inline = new(StringComparer.OrdinalIgnoreCase)
        {
            "a", "abbr", "b", "bdi", "bdo", "br", "cite", "code", "data", "del", "dfn", "em", "font", "i", "img", "ins",
            "kbd", "label", "mark", "q", "s", "samp", "small", "span", "strike", "strong", "sub", "sup", "time", "tt", "u",
            "var", "wbr",
        };

        private readonly List<string> _warnings = [];

        public ConvertedDocument Convert(HtmlDocument document)
        {
            var body = document.DocumentNode.SelectSingleNode("//body") ?? document.DocumentNode;
            var markdown = Blocks(body, tight: false).Text;
            return new ConvertedDocument(markdown.Length == 0 ? "" : markdown + "\n", _warnings);
        }

        private void Warn(string message)
        {
            if (!_warnings.Contains(message))
            {
                _warnings.Add(message);
            }
        }

        /// <summary>The children of a node as Markdown blocks. <paramref name="tight"/>: a list item, where a nested list follows directly.</summary>
        private (string Text, bool IsList) Blocks(HtmlNode node, bool tight)
        {
            var blocks = new List<(string Text, bool IsList)>();
            var inline = new StringBuilder();

            void Flush()
            {
                var text = Tidy(inline.ToString());
                inline.Clear();
                if (text.Length > 0)
                {
                    blocks.Add((EscapeLineStarts(text), false));
                }
            }

            foreach (var child in node.ChildNodes)
            {
                if (child.NodeType == HtmlNodeType.Text)
                {
                    inline.Append(TextOf(child));
                }
                else if (child.NodeType == HtmlNodeType.Element)
                {
                    var name = child.Name.ToLowerInvariant();
                    if (Skipped.Contains(name))
                    {
                        NoteSkipped(name);
                    }
                    else if (Inline.Contains(name))
                    {
                        RenderInline(child, inline);
                    }
                    else
                    {
                        Flush();
                        var block = Block(child, name);
                        if (block.Text.Length > 0)
                        {
                            blocks.Add(block);
                        }
                    }
                }
            }

            Flush();

            var result = new StringBuilder();
            for (var i = 0; i < blocks.Count; i++)
            {
                if (i > 0)
                {
                    result.Append(tight && blocks[i].IsList ? "\n" : "\n\n");
                }

                result.Append(blocks[i].Text);
            }

            return (result.ToString(), blocks.Count > 0 && blocks.All(b => b.IsList));
        }

        private void NoteSkipped(string name)
        {
            if (Embedded.Contains(name))
            {
                Warn("Embedded content (frames, scripts' output, video, drawings) was left out.");
            }
        }

        private (string Text, bool IsList) Block(HtmlNode element, string name)
        {
            switch (name)
            {
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    var heading = Tidy(InlineOf(element)).Replace('\n', ' ').Trim();
                    return (heading.Length == 0 ? "" : new string('#', name[1] - '0') + " " + heading, false);
                case "ul" or "ol":
                    return (List(element, ordered: name == "ol"), true);
                case "blockquote":
                    var quoted = Blocks(element, tight: false).Text;
                    return (quoted.Length == 0 ? "" : string.Join("\n", quoted.Split('\n').Select(l => l.Length == 0 ? ">" : "> " + l)), false);
                case "pre":
                    return (CodeBlock(element), false);
                case "hr":
                    return ("---", false);
                case "table":
                    return (Table(element), false);
                default:
                    return (Blocks(element, tight: false).Text, false);
            }
        }

        private string List(HtmlNode list, bool ordered)
        {
            var number = ordered ? list.GetAttributeValue("start", 1) : 0;
            var items = new List<string>();
            foreach (var item in list.ChildNodes.Where(n => n.NodeType == HtmlNodeType.Element && n.Name.Equals("li", StringComparison.OrdinalIgnoreCase)))
            {
                var task = TaskState(item);
                var content = Blocks(item, tight: true).Text;
                var marker = (ordered ? number++ + ". " : "- ") + (task is null ? "" : task.Value ? "[x] " : "[ ] ");
                var indent = new string(' ', ordered ? marker.Length : 2);
                var lines = content.Split('\n');
                items.Add(marker + lines[0] + string.Concat(lines.Skip(1).Select(l => "\n" + (l.Length == 0 ? "" : indent + l))));
            }

            return string.Join("\n", items);
        }

        /// <summary>Null when the item is not a task; otherwise whether its checkbox is checked.</summary>
        private static bool? TaskState(HtmlNode item)
        {
            var firstParagraph = item.ChildNodes.FirstOrDefault(n => n.NodeType == HtmlNodeType.Element && n.Name.Equals("p", StringComparison.OrdinalIgnoreCase));
            var candidates = item.ChildNodes.Concat(firstParagraph?.ChildNodes ?? Enumerable.Empty<HtmlNode>());
            foreach (var node in candidates)
            {
                if (node.NodeType == HtmlNodeType.Element
                    && node.Name.Equals("input", StringComparison.OrdinalIgnoreCase)
                    && node.GetAttributeValue("type", "").Equals("checkbox", StringComparison.OrdinalIgnoreCase))
                {
                    return node.Attributes.Contains("checked");
                }
            }

            return null;
        }

        private static string CodeBlock(HtmlNode pre)
        {
            var code = pre.ChildNodes.FirstOrDefault(n => n.NodeType == HtmlNodeType.Element && n.Name.Equals("code", StringComparison.OrdinalIgnoreCase));
            var language = "";
            foreach (var cls in (code ?? pre).GetClasses())
            {
                if (cls.StartsWith("language-", StringComparison.OrdinalIgnoreCase))
                {
                    language = cls["language-".Length..];
                }
                else if (cls.StartsWith("lang-", StringComparison.OrdinalIgnoreCase))
                {
                    language = cls["lang-".Length..];
                }
            }

            var text = HtmlEntity.DeEntitize(pre.InnerText).Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n');
            if (text.Trim().Length == 0)
            {
                return "";
            }

            var longest = BacktickRun().Matches(text).Select(m => m.Length).DefaultIfEmpty(0).Max();
            var fence = new string('`', Math.Max(3, longest + 1));
            return fence + language + "\n" + text + "\n" + fence;
        }

        private string Table(HtmlNode table)
        {
            var rows = table.Descendants("tr").Where(tr => tr.Ancestors("table").First() == table).ToList();
            var cells = rows
                .Select(tr => tr.ChildNodes.Where(n => n.NodeType == HtmlNodeType.Element
                    && (n.Name.Equals("td", StringComparison.OrdinalIgnoreCase) || n.Name.Equals("th", StringComparison.OrdinalIgnoreCase))).ToList())
                .Where(r => r.Count > 0)
                .ToList();
            if (cells.Count == 0)
            {
                return "";
            }

            if (cells.SelectMany(r => r).Any(c => c.GetAttributeValue("colspan", 1) > 1 || c.GetAttributeValue("rowspan", 1) > 1))
            {
                Warn("Merged table cells (colspan, rowspan) were split into ordinary cells.");
            }

            var columns = cells.Max(r => r.Count);
            string Row(List<HtmlNode> row) =>
                "| " + string.Join(" | ", Enumerable.Range(0, columns).Select(i => i < row.Count ? CellText(row[i]) : "")) + " |";

            var lines = new List<string> { Row(cells[0]), "| " + string.Join(" | ", Enumerable.Repeat("---", columns)) + " |" };
            lines.AddRange(cells.Skip(1).Select(Row));
            return string.Join("\n", lines);
        }

        private string CellText(HtmlNode cell) =>
            Tidy(InlineOf(cell)).Replace("\\\n", " ").Replace('\n', ' ').Replace("|", "\\|").Trim();

        private string InlineOf(HtmlNode node)
        {
            var sb = new StringBuilder();
            foreach (var child in node.ChildNodes)
            {
                RenderInline(child, sb);
            }

            return sb.ToString();
        }

        private void RenderInline(HtmlNode node, StringBuilder sb)
        {
            if (node.NodeType == HtmlNodeType.Text)
            {
                sb.Append(TextOf(node));
                return;
            }

            if (node.NodeType != HtmlNodeType.Element)
            {
                return;
            }

            var name = node.Name.ToLowerInvariant();
            if (Skipped.Contains(name))
            {
                NoteSkipped(name);
                return;
            }

            switch (name)
            {
                case "br":
                    sb.Append("\\\n");
                    break;
                case "strong" or "b":
                    Wrap(node, sb, "**");
                    break;
                case "em" or "i" or "cite":
                    Wrap(node, sb, "*");
                    break;
                case "del" or "s" or "strike":
                    Wrap(node, sb, "~~");
                    break;
                case "code" or "kbd" or "samp" or "tt":
                    var text = Collapse(HtmlEntity.DeEntitize(node.InnerText)).Trim();
                    if (text.Length > 0)
                    {
                        var longest = BacktickRun().Matches(text).Select(m => m.Length).DefaultIfEmpty(0).Max();
                        var fence = new string('`', longest + 1);
                        var pad = text.StartsWith('`') || text.EndsWith('`') ? " " : "";
                        sb.Append(fence).Append(pad).Append(text).Append(pad).Append(fence);
                    }

                    break;
                case "a":
                    Link(node, sb);
                    break;
                case "img":
                    Image(node, sb);
                    break;
                default:
                    foreach (var child in node.ChildNodes)
                    {
                        RenderInline(child, sb);
                    }

                    if (!Inline.Contains(name))
                    {
                        sb.Append(' ');
                    }

                    break;
            }
        }

        /// <summary>Markers hug the text: spaces at the edges of the content go outside them.</summary>
        private void Wrap(HtmlNode node, StringBuilder sb, string marker)
        {
            var inner = InlineOf(node);
            var trimmed = inner.Trim();
            if (trimmed.Length == 0)
            {
                sb.Append(inner);
                return;
            }

            sb.Append(inner[..(inner.Length - inner.TrimStart().Length)]);
            sb.Append(marker).Append(trimmed).Append(marker);
            sb.Append(inner[inner.TrimEnd().Length..]);
        }

        private void Link(HtmlNode node, StringBuilder sb)
        {
            var inner = InlineOf(node);
            var href = HtmlEntity.DeEntitize(node.GetAttributeValue("href", "")).Trim();
            if (inner.Trim().Length == 0 || href.Length == 0 || href.StartsWith('#'))
            {
                sb.Append(inner);
                return;
            }

            if (!IsSafeUrl(href))
            {
                Warn("Links that are not web, mail or relative addresses were kept as plain text.");
                sb.Append(inner);
                return;
            }

            var trimmed = inner.Trim();
            sb.Append(inner[..(inner.Length - inner.TrimStart().Length)]);
            sb.Append('[').Append(trimmed).Append("](").Append(Destination(href)).Append(')');
            sb.Append(inner[inner.TrimEnd().Length..]);
        }

        private void Image(HtmlNode node, StringBuilder sb)
        {
            var src = HtmlEntity.DeEntitize(node.GetAttributeValue("src", "")).Trim();
            var alt = Collapse(HtmlEntity.DeEntitize(node.GetAttributeValue("alt", ""))).Trim();
            if (src.Length == 0 || src.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || !IsSafeUrl(src))
            {
                Warn("Images embedded in the page were left out.");
                if (alt.Length > 0)
                {
                    sb.Append(EscapeInline(alt));
                }

                return;
            }

            sb.Append("![").Append(EscapeInline(alt)).Append("](").Append(Destination(src)).Append(')');
        }

        private static bool IsSafeUrl(string url)
        {
            var colon = url.IndexOf(':');
            if (colon < 0 || url.IndexOfAny(['/', '?', '#']) is var slash && slash >= 0 && slash < colon)
            {
                return true;
            }

            var scheme = url[..colon];
            return scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                || scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
                || scheme.Equals("mailto", StringComparison.OrdinalIgnoreCase);
        }

        private static string Destination(string url) =>
            url.Contains(' ') || url.Contains('(') || url.Contains(')') ? "<" + url.Replace("<", "%3C").Replace(">", "%3E") + ">" : url;

        private static string TextOf(HtmlNode node) => EscapeInline(Collapse(HtmlEntity.DeEntitize(node.InnerText)));

        private static string Collapse(string text) => WhitespaceRun().Replace(text, " ");

        /// <summary>Marks that would start Markdown formatting inside a line.</summary>
        private static string EscapeInline(string text)
        {
            var sb = new StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                var wordInside = i > 0 && i < text.Length - 1 && char.IsLetterOrDigit(text[i - 1]) && char.IsLetterOrDigit(text[i + 1]);
                if (c is '\\' or '*' or '`' or '[' or ']' or '<' or '~' || (c == '_' && !wordInside))
                {
                    sb.Append('\\');
                }

                sb.Append(c);
            }

            return sb.ToString();
        }

        /// <summary>Marks that would start a heading, quote, list or rule when they open a line.</summary>
        private static string EscapeLineStarts(string paragraph) =>
            string.Join("\n", paragraph.Split('\n').Select(line =>
                OrderedStart().Match(line) is { Success: true } ordered
                    ? line.Insert(ordered.Groups[1].Length, "\\")
                    : LineStart().IsMatch(line) ? "\\" + line : line));

        /// <summary>Trims the lines of a run of inline text and collapses what the page's layout left behind.</summary>
        private static string Tidy(string text) =>
            SpacesAroundBreak().Replace(MultipleSpaces().Replace(text, " "), "\n").Trim();

        [GeneratedRegex(@"\s+")]
        private static partial Regex WhitespaceRun();

        [GeneratedRegex("`+")]
        private static partial Regex BacktickRun();

        [GeneratedRegex(" {2,}")]
        private static partial Regex MultipleSpaces();

        [GeneratedRegex(" *\n *")]
        private static partial Regex SpacesAroundBreak();

        [GeneratedRegex(@"^(\d+)[.)]\s")]
        private static partial Regex OrderedStart();

        [GeneratedRegex(@"^(#{1,6}(\s|$)|>|[-+]\s|---+\s*$|===+\s*$)")]
        private static partial Regex LineStart();
    }
}
