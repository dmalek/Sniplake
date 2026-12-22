using System.Text;

namespace Sniplake.Core.Storage;

/// <summary>
/// Writes a document to a folder chosen by the user. A file is named after the title; an existing file is never
/// overwritten (a number is appended instead). Markdown is the text only, without the Sniplake header.
/// </summary>
public static class MarkdownExporter
{
    /// <summary>Exports the document as Markdown and returns the path of the file written.</summary>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static Task<string> ExportAsync(string title, string content, string folder, CancellationToken cancellationToken = default) =>
        WriteTextAsync(title, content, new ExportTarget(ExportFormat.Markdown, folder), cancellationToken);

    /// <summary>Writes <paramref name="text"/> (UTF-8) as a new file for the target and returns its path.</summary>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static async Task<string> WriteTextAsync(string title, string text, ExportTarget target, CancellationToken cancellationToken = default)
    {
        var path = FreePath(title, target);
        await File.WriteAllTextAsync(path, text, new UTF8Encoding(false), cancellationToken);
        return path;
    }

    /// <summary>The path of a file for the document that does not exist yet ("title.ext", "title-2.ext"...).</summary>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static string FreePath(string title, ExportTarget target)
    {
        if (!Directory.Exists(target.Folder))
        {
            throw new DirectoryNotFoundException(target.Folder);
        }

        var slug = DocumentFileName.Slugify(title);
        var path = Path.Combine(target.Folder, slug + target.Extension);
        for (var number = 2; File.Exists(path); number++)
        {
            path = Path.Combine(target.Folder, $"{slug}-{number}{target.Extension}");
        }

        return path;
    }
}
