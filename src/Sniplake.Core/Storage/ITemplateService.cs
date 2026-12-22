using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

public sealed record TemplateLoadResult(IReadOnlyList<DocumentTemplate> Templates, IReadOnlyList<DocumentLoadError> Errors);

public interface ITemplateService
{
    /// <summary>Loads all templates from <c>templates/</c>, sorted by name; invalid ones are reported as errors.</summary>
    Task<TemplateLoadResult> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The template to use for new documents in a folder: the one assigned to the folder or its nearest parent,
    /// otherwise "Default".
    /// </summary>
    Task<DocumentTemplate> GetForFolderAsync(string folderPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new (unsaved) document from a template, replacing <c>{{title}}</c>, <c>{{now}}</c>, <c>{{date}}</c>,
    /// <c>{{folder}}</c> and <c>{{content}}</c>. Only the header values that belong to every document (title, tags, dates...) are copied; other values in the template header are not.
    /// </summary>
    Document CreateDocument(
        DocumentTemplate template, string title, string folderPath, string? initialContent = null);

    // ---- Managing the templates themselves ------------------------------------------------------------------

    /// <summary>The raw text of a template file (header and body); null if the file does not exist.</summary>
    Task<string?> ReadTextAsync(string fileName, CancellationToken cancellationToken = default);

    /// <summary>Replaces the text of an existing template file. Any text is saved; use <see cref="Validate"/> to check it.</summary>
    Task SaveTextAsync(string fileName, string text, CancellationToken cancellationToken = default);

    /// <summary>A message describing why the text is not a usable template (invalid YAML header), or null if it is fine.</summary>
    string? Validate(string text);

    /// <summary>Creates a new template with the given display name, starting from the default template. Returns its file name.</summary>
    Task<string> CreateTemplateAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Changes the display name (the <c>_name</c> field) of a template; the file name stays.</summary>
    Task RenameTemplateAsync(string fileName, string newName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a template and removes the folder assignments that used it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The default template cannot be deleted.</exception>
    Task DeleteTemplateAsync(string fileName, CancellationToken cancellationToken = default);
}
