namespace Sniplake.ViewModels.Editor;

/// <summary>
/// Opens a document in a window of its own. The view project implements it; a document that already has a window is brought
/// to the front instead of being opened a second time.
/// </summary>
public interface IEditorWindowService
{
    /// <summary>Opens the project document with this path (relative to the projects folder) in its own editor window.</summary>
    void Open(string path);

    /// <summary>Shows the text of a saved version (Markdown) rendered and read only in a window of its own; every call opens a new window.</summary>
    void OpenVersion(string title, string markdown);

    /// <summary>Whether a window whose document satisfies <paramref name="affected"/> has unsaved changes.</summary>
    bool HasUnsaved(Func<string, bool> affected);

    /// <summary>
    /// Closes the windows whose document satisfies <paramref name="affected"/>, saving the unsaved ones first. False, and nothing
    /// closed, when one of them could not be saved (its window shows why).
    /// </summary>
    Task<bool> SaveAndCloseAsync(Func<string, bool> affected);
}

/// <summary>Used where no windows are wired (tests, design time): nothing opens.</summary>
public sealed class NoEditorWindows : IEditorWindowService
{
    public void Open(string path)
    {
    }

    public void OpenVersion(string title, string markdown)
    {
    }

    public bool HasUnsaved(Func<string, bool> affected) => false;

    public Task<bool> SaveAndCloseAsync(Func<string, bool> affected) => Task.FromResult(true);
}
