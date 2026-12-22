using Sniplake.Core.Items;
using Sniplake.Core.Models;

namespace Sniplake.Core.Import;

/// <summary>
/// Imports files as items. The application and the MCP server both go through it, and nothing else saves imported items.
/// Each file passes the same steps: read and convert to Markdown (a converter per format), take the header values out of
/// the text, decide title, tags and fields, and create the item with <see cref="ItemCreator"/>, which is also what the MCP tool
/// <c>create_document</c> uses, so a document made from a file is the document the same text sent as text would have been. The source
/// file is only read: never changed, moved or deleted. One file that fails does not stop the others.
/// </summary>
public sealed class ImportService
{
    public const long DefaultMaxFileBytes = 10L * 1024 * 1024;

    private readonly ImportConverters _converters;
    private readonly IImportLog? _log;

    public ImportService(ImportConverters converters, IImportLog? log = null)
    {
        _converters = converters;
        _log = log;
    }

    /// <summary>The extensions that can be imported, from the registered converters.</summary>
    public IReadOnlyList<string> SupportedExtensions => _converters.SupportedExtensions;

    /// <summary>Phase 1: Markdown files only.</summary>
    public static ImportService CreateDefault(IImportLog? log = null) => new(ImportConverters.Default(), log);

    public async Task<ImportResult> ImportAsync(ImportRequest request, CancellationToken cancellationToken = default)
    {
        var context = await PrepareAsync(request, cancellationToken);
        var results = new List<ImportFileResult>();
        foreach (var file in request.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = context.Failure is { } failure
                ? Failed(file, 0, failure, context.Rejection)
                : await ImportFileAsync(request, context, file, cancellationToken);
            results.Add(result);
            WriteLog(request, file, result);
        }
        return new ImportResult(results);
    }

    /// <summary>What is the same for every file: the template and the field names it knows, or why the request as a whole cannot work.</summary>
    private static async Task<RequestContext> PrepareAsync(ImportRequest request, CancellationToken cancellationToken)
    {
        var folder = request.Folder.Replace('\\', '/').Trim('/');
        if (!FolderExists(request.Target, folder))
        {
            return new RequestContext(
                null,
                new ImportException(
                    ImportFailure.FolderMissing,
                    folder.Length == 0
                        ? "No folder was given. Documents are saved in a folder of a project, never in its top level; name an existing folder."
                        : $"The folder '{folder}' does not exist, and folders are never created by an import."));
        }

        try
        {
            var template = await ItemCreator.LoadTemplateAsync(request.Target, request.Template, folder, cancellationToken, request.Kind);
            return new RequestContext(template, null);
        }
        catch (ItemRejectedException ex)
        {
            return new RequestContext(null, new ImportException(ImportFailure.Rejected, ex.Message), ex.Reason);
        }
    }

    private async Task<ImportFileResult> ImportFileAsync(
        ImportRequest request, RequestContext context, ImportFile file, CancellationToken cancellationToken)
    {
        long bytes = 0;
        try
        {
            var source = file.Source;
            var extension = source.Extension;
            var converter = _converters.Find(extension)
                            ?? throw new ImportException(
                                ImportFailure.UnsupportedFormat,
                                $"The format '{extension}' is not supported. Supported: {string.Join(", ", _converters.SupportedExtensions)}.");

            bytes = source.Length;
            if (bytes > request.MaxFileBytes)
            {
                throw new ImportException(
                    ImportFailure.TooLarge,
                    $"The file is {bytes / 1024} KB, more than the limit of {request.MaxFileBytes / 1024} KB.");
            }

            ConvertedDocument converted;
            using (var stream = source.Open())
            {
                converted = converter.Convert(stream);
            }

            var document = ImportDocument.Parse(converted.Markdown);
            var warnings = new List<string>(converted.Warnings);

            warnings.AddRange(document.HeaderWarnings());

            var tags = request.Tags.Concat(file.Tags ?? []).Concat(ValidHeaderTags(document, warnings)).ToList();
            var title = ChooseTitle(file, document, source);
            var folder = request.Folder.Replace('\\', '/').Trim('/');

            var created = await ItemCreator.CreateAsync(request.Target, new ItemDraft
            {
                Title = title,
                Content = document.Body,
                Folder = folder,
                Kind = request.Kind,
                Template = request.Template,
                Complete = request.Complete,
                Tags = tags,
                AccessTag = request.AccessTag,
                EncodeLinkSpaces = false, // the file is kept as it is
                MaxContentChars = int.MaxValue, // the size of the file is limited instead
            }, cancellationToken);

            var broken = document.BrokenRelativeLinks(path => LinkTargetExists(request.Target, folder, path));
            if (broken > 0)
            {
                warnings.Add($"{broken} relative link(s) or image(s) do not lead to an existing file next to the new item.");
            }

            return new ImportFileResult(
                source.Name, created.Document.RelativePath, created.Document.Title, bytes, document.Headings, warnings);
        }
        catch (ImportException ex)
        {
            return Failed(file, bytes, ex);
        }
        catch (ItemRejectedException ex)
        {
            return new ImportFileResult(file.Source.Name, null, null, bytes, 0, [], ex.Message, ImportFailure.Rejected, ex.Reason);
        }
    }

    /// <summary>
    /// The title the file would get without one given in the request (for a dialog that offers it): from its header, its first
    /// heading or its name. The file name when it cannot be read.
    /// </summary>
    public string SuggestTitle(IImportSource source, long maxFileBytes = DefaultMaxFileBytes)
    {
        try
        {
            if (_converters.Find(source.Extension) is { } converter && source.Length <= maxFileBytes)
            {
                using var stream = source.Open();
                return ChooseTitle(new ImportFile(source), ImportDocument.Parse(converter.Convert(stream).Markdown), source);
            }
        }
        catch (ImportException)
        {
            // fall back to the name
        }
        return Path.GetFileNameWithoutExtension(source.Name);
    }

    private static string ChooseTitle(ImportFile file, ImportDocument document, IImportSource source)
    {
        if (!string.IsNullOrWhiteSpace(file.Title))
        {
            return file.Title; // given for this file: used as it is, and refused by the item rules if it is not a title
        }

        var name = Path.GetFileNameWithoutExtension(source.Name);
        foreach (var candidate in new[] { document.HeaderTitle, document.FirstHeading, name })
        {
            if (candidate is { Length: > 0 and <= ItemInput.MaxTitleChars } && !candidate.Any(char.IsControl))
            {
                return candidate;
            }
        }
        return name;
    }

    private static IEnumerable<string> ValidHeaderTags(ImportDocument document, List<string> warnings)
    {
        var valid = new List<string>();
        var dropped = 0;
        foreach (var tag in document.HeaderTags.Select(t => t.Trim()).Where(t => t.Length > 0))
        {
            if (tag.Length <= ItemInput.MaxTagChars && Settings.McpSettingsRules.IsValidTag(tag))
            {
                valid.Add(tag);
            }
            else
            {
                dropped++;
            }
        }
        if (dropped > 0)
        {
            warnings.Add($"{dropped} tag(s) in the header were ignored (a tag must be short text without commas or line breaks).");
        }
        return valid;
    }

    private static bool FolderExists(IItemTarget target, string folder)
    {
        if (folder.Length == 0)
        {
            return false; // a document is never saved at the top level of a project (the caller picks a folder)
        }

        try
        {
            // The top level of a target without a project is a place for documents (the MCP tools name a folder themselves).
            return Directory.Exists(target.Resolver.ResolveFolder(folder));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool LinkTargetExists(IItemTarget target, string folder, string relativePath)
    {
        try
        {
            return File.Exists(Path.GetFullPath(Path.Combine(target.Resolver.ResolveFolder(folder), relativePath)));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }

    private static ImportFileResult Failed(ImportFile file, long bytes, ImportException ex, ItemRejection? rejection = null) =>
        new(file.Source.Name, null, null, bytes, 0, [], ex.Message, ex.Failure, rejection);

    private void WriteLog(ImportRequest request, ImportFile file, ImportFileResult result) =>
        _log?.Write(new ImportLogEntry(
            DateTimeOffset.Now, request.Initiator, request.Workspace, file.Source.Origin, result.Bytes, result.Path ?? string.Empty, result.Error ?? string.Empty));

    private sealed record RequestContext(DocumentTemplate? Template, ImportException? Failure, ItemRejection? Rejection = null);
}
