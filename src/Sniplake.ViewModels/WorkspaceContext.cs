namespace Sniplake.ViewModels;

/// <summary>
/// The one place that knows the current workspace. Components observe <see cref="Changed"/> and re-read <see cref="Current"/>
/// instead of keeping references to a workspace's services, so a reload only replaces the session.
/// </summary>
public sealed class WorkspaceContext
{
    private readonly WorkspaceLoader _loader;

    public WorkspaceContext(WorkspaceLoader loader) => _loader = loader;

    /// <summary>The loaded workspace; null until the first successful load, and kept when a later reload fails.</summary>
    public WorkspaceSession? Current { get; private set; }

    public WorkspaceLoadResult? LastResult { get; private set; }

    public event EventHandler? Changed;

    /// <summary>
    /// Raised when an editor (the one of the main window or an editor window) changed the header of a document (status, type, flag,
    /// tags, hand-off), so the list and the tree show it without being refreshed by hand.
    /// </summary>
    public event EventHandler? DocumentsChanged;

    public void NotifyDocumentsChanged() => DocumentsChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Raised when an editor saved a document (its text or header), so the other editors that show it read it again.</summary>
    public event EventHandler<DocumentSavedEventArgs>? DocumentSaved;

    public void NotifyDocumentSaved(object source, string path) => DocumentSaved?.Invoke(this, new DocumentSavedEventArgs(source, path));

    public async Task<WorkspaceLoadResult> LoadAsync(CancellationToken cancellationToken = default)
    {
        var result = await _loader.LoadAsync(cancellationToken);
        LastResult = result;
        if (result.Session is not null)
        {
            Current = result.Session;
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }
}
