using Sniplake.Core.Markdown;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Editor;

/// <summary>Exports a document as a file in the chosen format (Markdown or HTML); the files are always light, whatever the theme.</summary>
public sealed class DocumentExporter
{
    private readonly MarkdownHtmlRenderer _renderer = new();

    /// <summary>Writes the document and returns the path of the file. For <see cref="ExportFormat.MarkdownFile"/> <paramref name="markdown"/> is the whole file text.</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    public async Task<string> ExportAsync(string title, string markdown, ExportTarget target) =>
        target.Format == ExportFormat.Html
            ? await MarkdownExporter.WriteTextAsync(title, _renderer.RenderExportPage(title, markdown, ReadMermaidScript(), target.Theme), target)
            : await MarkdownExporter.WriteTextAsync(title, markdown, target);

    // Mermaid.js is part of an HTML file that has diagrams, so the file works anywhere; without the script the diagrams stay as code.
    private static string? ReadMermaidScript()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Assets", "mermaid", "mermaid.min.js");
        return File.Exists(file) ? File.ReadAllText(file) : null;
    }
}
