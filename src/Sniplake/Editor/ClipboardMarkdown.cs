using Avalonia.Input;
using Avalonia.Input.Platform;
using Sniplake.Core.Import;

namespace Sniplake.Editor;

/// <summary>
/// What the clipboard holds as Markdown: HTML with structure (a copied web page, a Word document, an AI chat) is converted with
/// <see cref="HtmlImportConverter"/>, everything else comes as the plain text. Reading never changes the clipboard.
/// </summary>
public static class ClipboardMarkdown
{
    public static async Task<string?> ReadAsync(IClipboard clipboard, bool plainTextOnly = false)
    {
        using var data = await clipboard.TryGetDataAsync();
        if (data is null)
        {
            return null;
        }

        if (!plainTextOnly && await ReadHtmlAsync(data) is { } html && HtmlImportConverter.HasStructure(html))
        {
            var markdown = HtmlImportConverter.ConvertHtml(html).Markdown.TrimEnd('\n');
            if (markdown.Trim().Length > 0)
            {
                return markdown;
            }
        }

        return await data.TryGetTextAsync();
    }

    private static async Task<string?> ReadHtmlAsync(IAsyncDataTransfer data)
    {
        foreach (var format in data.Formats)
        {
            if (!format.Identifier.Contains("html", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            switch (format)
            {
                case DataFormat<string> text when await data.TryGetValueAsync(text) is { } value:
                    return value;
                case DataFormat<byte[]> bytes when await data.TryGetValueAsync(bytes) is { } raw:
                    return System.Text.Encoding.UTF8.GetString(raw);
            }
        }

        return null;
    }
}
