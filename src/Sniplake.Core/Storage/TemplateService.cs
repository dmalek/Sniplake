using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

public sealed class TemplateService : ITemplateService
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    // One pass over the text, so a replaced value is never scanned for placeholders again.
    private static readonly Regex Placeholder = new(@"{{(title|now|date|folder|content)}}", RegexOptions.Compiled);

    private readonly RootFolderPaths _paths;
    private readonly DocumentSerializer _serializer;
    private readonly FolderTemplateAssignments _assignments;
    private readonly TimeProvider _timeProvider;

    public TemplateService(
        RootFolderPaths paths,
        DocumentSerializer serializer,
        FolderTemplateAssignments assignments,
        TimeProvider? timeProvider = null)
    {
        _paths = paths;
        _serializer = serializer;
        _assignments = assignments;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<TemplateLoadResult> ListAsync(CancellationToken cancellationToken = default)
    {
        var templates = new List<DocumentTemplate>();
        var errors = new List<DocumentLoadError>();

        if (Directory.Exists(_paths.Templates))
        {
            var files = Directory.EnumerateFiles(_paths.Templates, "*" + DocumentFileName.Extension)
                .Order(StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                try
                {
                    var text = await File.ReadAllTextAsync(file, Utf8NoBom, cancellationToken);
                    templates.Add(Parse(text, Path.GetFileName(file)));
                }
                catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
                {
                    errors.Add(new DocumentLoadError(Path.GetFileName(file), ex.Message));
                }
            }
        }

        templates.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return new TemplateLoadResult(templates, errors);
    }

    public async Task<DocumentTemplate> GetForFolderAsync(string folderPath, CancellationToken cancellationToken = default)
    {
        var assigned = await _assignments.GetAsync(folderPath, cancellationToken);
        if (assigned is not null && await TryLoadAsync(assigned, cancellationToken) is { } template)
        {
            return template;
        }

        return await TryLoadAsync(RootFolderService.DefaultTemplateFileName, cancellationToken)
               ?? Parse(RootFolderService.DefaultTemplateText, RootFolderService.DefaultTemplateFileName);
    }

    public Document CreateDocument(
        DocumentTemplate template, string title, string folderPath, string? initialContent = null)
    {
        // A structured template without a {{content}} place would silently drop the text (e.g. a pasted text):
        // it becomes the whole body instead (the empty skeleton would only sit in front of a finished text); the header fields stay.
        if (!string.IsNullOrWhiteSpace(initialContent)
            && !template.Content.Contains("{{content}}", StringComparison.Ordinal)
            )
        {
            template = new DocumentTemplate
            {
                FileName = template.FileName, Name = template.Name, Fields = template.Fields,
                Content = "{{content}}\n",
            };
        }

        var now = _timeProvider.GetLocalNow().DateTime;
        var values = new Dictionary<string, string>
        {
            ["{{title}}"] = title,
            ["{{now}}"] = now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
            ["{{date}}"] = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["{{folder}}"] = FolderPathResolver.Normalize(folderPath),
            ["{{content}}"] = initialContent ?? string.Empty,
        };

        var header = template.Fields
            .Select(f => new KeyValuePair<string, object?>(f.Key, Replace(f.Value, values)))
            .ToList();

        var document = _serializer.FromHeader(header, (string)Replace(template.Content, values)!, title);
        document.FolderPath = FolderPathResolver.Normalize(folderPath);
        return document;
    }

    private async Task<DocumentTemplate?> TryLoadAsync(string fileName, CancellationToken cancellationToken)
    {
        // The name comes from .folders.json: never follow it outside the templates folder.
        if (fileName != Path.GetFileName(fileName))
        {
            return null;
        }

        var path = Path.Combine(_paths.Templates, fileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return Parse(await File.ReadAllTextAsync(path, Utf8NoBom, cancellationToken), fileName);
        }
        catch (Exception ex) when (ex is DocumentFormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private DocumentTemplate Parse(string text, string fileName)
    {
        var (header, body) = _serializer.ParseRaw(text);
        var fallbackName = Path.GetFileNameWithoutExtension(fileName);

        var template = new DocumentTemplate { FileName = fileName, Name = fallbackName, Content = body };
        foreach (var (key, value) in header ?? new Dictionary<string, object?>())
        {
            if (key == "_name")
            {
                template.Name = value?.ToString() is { Length: > 0 } name ? name : fallbackName;
            }
            else if (DocumentHeaderKeys.IsDocumentKey(key))
            {
                template.Fields[key] = value;
            }
        }
        return template;
    }

    /// <summary>Replaces placeholders in strings, also inside lists and maps; other values are kept as they are.</summary>
    private static object? Replace(object? value, Dictionary<string, string> values) => value switch
    {
        string text => Placeholder.Replace(text, match => values[match.Value]),
        IList<object?> list => list.Select(item => Replace(item, values)).ToList(),
        IDictionary<object, object?> map => map.ToDictionary(p => p.Key, p => Replace(p.Value, values)),
        _ => value,
    };

    // ---- Managing the templates themselves ------------------------------------------------------------------

    public async Task<string?> ReadTextAsync(string fileName, CancellationToken cancellationToken = default)
    {
        var path = ResolveTemplateFile(fileName);
        if (!File.Exists(path))
        {
            return null;
        }

        // Share read/write/delete so that reading never blocks an editor working on the same file.
        await using var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, useAsync: true);
        using var reader = new StreamReader(stream, Utf8NoBom, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    public async Task SaveTextAsync(string fileName, string text, CancellationToken cancellationToken = default)
    {
        var path = ResolveTemplateFile(fileName);
        await WriteAtomicallyAsync(path, text, cancellationToken);
    }

    public string? Validate(string text)
    {
        try
        {
            _serializer.ParseRaw(text);
            return null;
        }
        catch (DocumentFormatException ex)
        {
            return ex.Message;
        }
    }

    public async Task<string> CreateTemplateAsync(string name, CancellationToken cancellationToken = default)
    {
        var displayName = name.Trim();
        Directory.CreateDirectory(_paths.Templates);

        var stem = DocumentFileName.Slugify(displayName);
        string fileName;
        for (var number = 1; ; number++)
        {
            fileName = (number == 1 ? stem : $"{stem}-{number}") + DocumentFileName.Extension;
            if (!File.Exists(Path.Combine(_paths.Templates, fileName)))
            {
                break;
            }
        }

        // Start from the default template, under the new name.
        var (header, body) = _serializer.ParseRaw(RootFolderService.DefaultTemplateText);
        var text = _serializer.SerializeRaw(WithName(header, displayName), body);
        await WriteAtomicallyAsync(Path.Combine(_paths.Templates, fileName), text, cancellationToken);
        return fileName;
    }

    public async Task RenameTemplateAsync(string fileName, string newName, CancellationToken cancellationToken = default)
    {
        var text = await ReadTextAsync(fileName, cancellationToken)
                   ?? throw new FileNotFoundException($"The template '{fileName}' no longer exists.", fileName);

        var (header, body) = _serializer.ParseRaw(text);
        var renamed = _serializer.SerializeRaw(WithName(header, newName.Trim()), body);
        await WriteAtomicallyAsync(ResolveTemplateFile(fileName), renamed, cancellationToken);
    }

    public async Task DeleteTemplateAsync(string fileName, CancellationToken cancellationToken = default)
    {
        if (fileName.Equals(RootFolderService.DefaultTemplateFileName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The default template cannot be deleted.");
        }

        if (DocumentKinds.IsKindTemplateFile(fileName))
        {
            throw new InvalidOperationException("The template of a document kind cannot be deleted.");
        }

        File.Delete(ResolveTemplateFile(fileName));
        await _assignments.RemoveTemplateAsync(fileName, cancellationToken);
    }

    /// <summary>The header with <c>_name</c> first (replacing any earlier value), followed by the other fields.</summary>
    private static IEnumerable<KeyValuePair<string, object?>> WithName(
        IEnumerable<KeyValuePair<string, object?>>? header, string name)
    {
        yield return new KeyValuePair<string, object?>("_name", name);
        foreach (var field in header ?? [])
        {
            if (field.Key != "_name")
            {
                yield return field;
            }
        }
    }

    /// <summary>The full path of a template file; the name must not point outside <c>templates/</c>.</summary>
    private string ResolveTemplateFile(string fileName)
    {
        if (fileName.Length == 0
            || fileName != Path.GetFileName(fileName)
            || !fileName.EndsWith(DocumentFileName.Extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Invalid template file name.", nameof(fileName));
        }
        return Path.Combine(_paths.Templates, fileName);
    }

    private static async Task WriteAtomicallyAsync(string path, string text, CancellationToken cancellationToken)
    {
        // Write to a temp file first so a crash cannot leave a half-written template.
        var tempPath = path + ".tmp";
        await File.WriteAllTextAsync(tempPath, text, Utf8NoBom, cancellationToken);
        File.Move(tempPath, path, overwrite: true);
    }
}
