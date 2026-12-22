using Sniplake.Core.Models;
using Sniplake.Core.Search;

namespace Sniplake.Core.Storage;

/// <summary>
/// Creates, renames, moves and deletes documents and keeps the <see cref="DocumentIndex"/> in step, so the lists in
/// the app show the change at once (the file watcher would only notice it a moment later).
/// </summary>
public sealed class DocumentService
{
    private readonly ITemplateService _templates;
    private readonly IDocumentRepository _repository;
    private readonly IDocumentFolderService _folders;
    private readonly DocumentIndex _index;
    private readonly Settings.McpAutoTag? _autoTag;
    private readonly ProjectInfoService? _projectInfo;

    public DocumentService(
        ITemplateService templates, IDocumentRepository repository, IDocumentFolderService folders, DocumentIndex index,
        Settings.McpAutoTag? autoTag = null, ProjectInfoService? projectInfo = null)
    {
        _projectInfo = projectInfo;
        _autoTag = autoTag;
        _templates = templates;
        _repository = repository;
        _folders = folders;
        _index = index;
    }

    /// <summary>
    /// Creates and saves a document in <paramref name="folderPath"/> (created if missing). The template is the given
    /// one, or else the default for the folder; <paramref name="initialContent"/> becomes <c>{{content}}</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The folder path is not valid.</exception>
    public async Task<Document> CreateAsync(
        string folderPath, string title, DocumentTemplate? template = null, string? initialContent = null,
        CancellationToken cancellationToken = default, DocumentKind? kind = null)
    {
        var folder = FolderPathResolver.Normalize(folderPath);
        await _folders.EnsureAsync(folder, cancellationToken);

        template ??= await _templates.GetForFolderAsync(folder, cancellationToken);
        var document = _templates.CreateDocument(template, title, folder, initialContent);
        if (_projectInfo is not null && ProjectStatuses.ProjectOf(folder) is { } project)
        {
            var info = await _projectInfo.GetAsync(project, cancellationToken);
            ProjectStatuses.ApplyDefault(document, info);
        }

        if (kind is { } wanted)
        {
            DocumentKindField.Set(document, wanted); // the kind is written into the document; without one it has none
        }

        if (_autoTag?.Tag is { } tag && !document.Tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase))
        {
            document.Tags.Add(tag);
        }

        await _repository.SaveAsync(document, cancellationToken: cancellationToken);
        _index.Update(document);
        return document;
    }

    /// <summary>Changes the title and renames the file to match. Returns the renamed document.</summary>
    public async Task<Document> RenameAsync(string relativePath, string newTitle, CancellationToken cancellationToken = default)
    {
        var document = await LoadRequiredAsync(relativePath, cancellationToken);

        await _repository.RenameAsync(document, newTitle, cancellationToken);
        ReplaceInIndex(relativePath, document);
        return document;
    }

    /// <summary>Moves the document into another folder (created if missing). Returns the moved document.</summary>
    /// <exception cref="ArgumentException">The folder path is not valid.</exception>
    public async Task<Document> MoveAsync(string relativePath, string folderPath, CancellationToken cancellationToken = default)
    {
        var document = await LoadRequiredAsync(relativePath, cancellationToken);
        var folder = FolderPathResolver.Normalize(folderPath);

        await _folders.EnsureAsync(folder, cancellationToken);
        await _repository.MoveAsync(document, folder, cancellationToken);
        ReplaceInIndex(relativePath, document);
        return document;
    }

    /// <summary>Adds the tag to the document or removes it (case-insensitive). Returns the saved document.</summary>
    public async Task<Document> SetTagAsync(string relativePath, string tag, bool present, CancellationToken cancellationToken = default)
    {
        var document = await LoadRequiredAsync(relativePath, cancellationToken);

        document.Tags.RemoveAll(t => string.Equals(t, tag, StringComparison.CurrentCultureIgnoreCase));
        if (present)
        {
            document.Tags.Add(tag);
        }

        await _repository.SaveAsync(document, cancellationToken: cancellationToken);
        _index.Update(document);
        return document;
    }

    /// <summary>Flags or unflags the document. Returns the saved document.</summary>
    public async Task<Document> SetFlaggedAsync(string relativePath, bool flagged, CancellationToken cancellationToken = default)
    {
        var document = await LoadRequiredAsync(relativePath, cancellationToken);

        document.Flagged = flagged;
        await _repository.SaveAsync(document, cancellationToken: cancellationToken);
        _index.Update(document);
        return document;
    }

    /// <summary>
    /// Sets the status of a project document (the hand-off of an out document is kept). Returns the saved document.
    /// </summary>
    public async Task<Document> SetStatusAsync(string relativePath, DocumentStatus status, CancellationToken cancellationToken = default)
    {
        var document = await LoadRequiredAsync(relativePath, cancellationToken);
        DocumentStatusField.Set(document, status);
        await _repository.SaveAsync(document, cancellationToken: cancellationToken);
        _index.Update(document);
        return document;
    }

    /// <summary>Hands a project document off: sets its status to Out with the given hand-off (all of it optional). Returns the saved document.</summary>
    public async Task<Document> HandOffAsync(string relativePath, HandOff handOff, CancellationToken cancellationToken = default)
    {
        var document = await LoadRequiredAsync(relativePath, cancellationToken);
        DocumentStatusField.Set(document, DocumentStatus.Out, handOff);
        await _repository.SaveAsync(document, cancellationToken: cancellationToken);
        _index.Update(document);
        return document;
    }

    public async Task DeleteAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var document = await LoadRequiredAsync(relativePath, cancellationToken);

        await _repository.DeleteAsync(document, cancellationToken);
        _index.Remove(relativePath);
    }

    private async Task<Document> LoadRequiredAsync(string relativePath, CancellationToken cancellationToken) =>
        await _repository.LoadAsync(relativePath, cancellationToken)
        ?? throw new FileNotFoundException($"The document '{relativePath}' no longer exists.", relativePath);

    private void ReplaceInIndex(string oldRelativePath, Document document)
    {
        _index.Remove(oldRelativePath);
        _index.Update(document);
    }
}
