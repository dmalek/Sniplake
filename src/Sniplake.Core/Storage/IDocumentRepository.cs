using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

/// <summary>A document file that could not be read; the other documents still load.</summary>
public sealed record DocumentLoadError(string RelativePath, string Message);

public sealed record DocumentLoadResult(IReadOnlyList<Document> Documents, IReadOnlyList<DocumentLoadError> Errors);

public interface IDocumentRepository
{
    /// <summary>Loads every <c>.md</c> file under the folder, including subfolders.</summary>
    Task<DocumentLoadResult> LoadAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Loads one document by its path relative to the folder; null if the file does not exist.</summary>
    /// <exception cref="DocumentFormatException">The document header is invalid.</exception>
    Task<Document?> LoadAsync(string relativePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the document. A new document (no <see cref="Document.FileName"/>) gets a file name derived from its title,
    /// numbered if taken. Sets <see cref="Document.Created"/> if missing and always updates <see cref="Document.Updated"/>.
    /// </summary>
    /// <param name="overwriteExternalChanges">
    /// If false, saving fails when the file was changed by someone else since the document was loaded or last saved.
    /// </param>
    /// <exception cref="DocumentConflictException">The file was changed outside the app.</exception>
    Task SaveAsync(Document document, bool overwriteExternalChanges = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves the document's file into another folder (created if missing) and updates <see cref="Document.FolderPath"/>
    /// and <see cref="Document.FileName"/>; the name gets a number if the target folder already has that name.
    /// </summary>
    Task MoveAsync(Document document, string newFolderPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives the document a new title and renames its file to match (numbered if taken).
    /// </summary>
    /// <exception cref="DocumentConflictException">The file was changed outside the app since it was loaded.</exception>
    Task RenameAsync(Document document, string newTitle, CancellationToken cancellationToken = default);

    /// <summary>Deletes the document's file; does nothing if it is already gone.</summary>
    Task DeleteAsync(Document document, CancellationToken cancellationToken = default);
}
