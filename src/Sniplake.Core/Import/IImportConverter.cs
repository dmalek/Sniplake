using System.Text;

namespace Sniplake.Core.Import;

/// <summary>The Markdown a converter made, with what it noticed on the way.</summary>
/// <param name="Markdown">The text of the document with line breaks as <c>\n</c>; it may still start with a YAML header.</param>
/// <param name="Warnings">Things lost or changed in the conversion; they do not stop the import.</param>
public sealed record ConvertedDocument(string Markdown, IReadOnlyList<string> Warnings);

/// <summary>
/// Turns the bytes of one kind of file into Markdown. A new format (<c>.html</c>, <c>.docx</c>...) is added by writing a
/// converter and registering it; the import service, the MCP tool and the application do not change.
/// </summary>
public interface IImportConverter
{
    /// <summary>The extensions it handles, with the dot.</summary>
    IReadOnlyCollection<string> Extensions { get; }

    bool CanHandle(string extension);

    /// <exception cref="ImportException">The content cannot be converted.</exception>
    ConvertedDocument Convert(Stream stream);
}

/// <summary>A <c>.md</c> file as it is: UTF-8 (a byte order mark is dropped) with line breaks made <c>\n</c>.</summary>
public sealed class MarkdownPassthroughConverter : IImportConverter
{
    private static readonly string[] Handled = [".md"];

    public IReadOnlyCollection<string> Extensions => Handled;

    public bool CanHandle(string extension) => Handled.Contains(extension, StringComparer.OrdinalIgnoreCase);

    public ConvertedDocument Convert(Stream stream)
    {
        string text;
        try
        {
            using var reader = new StreamReader(stream, new UTF8Encoding(false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: true);
            text = reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            throw new ImportException(ImportFailure.InvalidDocument, "The file is not valid UTF-8 text.");
        }
        catch (IOException)
        {
            throw new ImportException(ImportFailure.ReadFailed, "The file could not be read.");
        }

        if (text.Contains('\0'))
        {
            throw new ImportException(ImportFailure.InvalidDocument, "The file is not a text document.");
        }

        return new ConvertedDocument(text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'), []);
    }
}

/// <summary>The registered converters. The list of supported extensions comes from them.</summary>
public sealed class ImportConverters
{
    private readonly IReadOnlyList<IImportConverter> _converters;

    public ImportConverters(IEnumerable<IImportConverter> converters)
    {
        _converters = converters.ToList();
    }

    /// <summary>Markdown and HTML files.</summary>
    public static ImportConverters Default() => new([new MarkdownPassthroughConverter(), new HtmlImportConverter()]);

    public IReadOnlyList<string> SupportedExtensions =>
        _converters.SelectMany(c => c.Extensions).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

    public IImportConverter? Find(string extension) => _converters.FirstOrDefault(c => c.CanHandle(extension));
}
