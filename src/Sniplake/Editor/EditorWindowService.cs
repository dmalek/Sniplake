using Avalonia.Controls;
using Sniplake.ViewModels;
using Sniplake.ViewModels.Editor;

namespace Sniplake.Editor;

/// <summary>Opens documents in <see cref="EditorWindow"/>s; a document that already has a window gets that window back to the front.</summary>
public sealed class EditorWindowService : IEditorWindowService
{
    private readonly WorkspaceContext _workspace;
    private readonly OpenDocumentRegistry _registry = new();
    private readonly List<(object Scope, string Path, EditorWindow Window)> _windows = [];

    private readonly Sniplake.ViewModels.Dialogs.IDialogService? _dialogs;

    private readonly IFileLauncher? _launcher;

    public EditorWindowService(WorkspaceContext workspace, Sniplake.ViewModels.Dialogs.IDialogService? dialogs = null, IFileLauncher? launcher = null)
    {
        _workspace = workspace;
        _dialogs = dialogs;
        _launcher = launcher;
    }

    public void Open(string path)
    {
        if (_workspace.Current is not { } session)
        {
            return;
        }

        var scope = session.ProjectDocuments;
        if (_registry.TryActivate(scope, path))
        {
            return;
        }

        var editor = new DocumentEditorViewModel(_workspace, _dialogs) { Launcher = _launcher };
        var window = new EditorWindow(editor);
        _registry.TryRegister(scope, path, () =>
        {
            if (window.WindowState == WindowState.Minimized)
            {
                window.WindowState = WindowState.Normal;
            }

            window.Activate();
        });
        _windows.Add((scope, path, window));
        window.Closed += (_, _) =>
        {
            editor.Dispose();
            _registry.Unregister(scope, path);
            _windows.RemoveAll(w => w.Window == window);
        };
        window.Show();
        _ = editor.OpenPathAsync(path);
    }

    public void OpenVersion(string title, string markdown) => new VersionWindow(title, markdown).Show();

    public bool HasUnsaved(Func<string, bool> affected) => Affected(affected).Any(w => w.IsDirty);

    public async Task<bool> SaveAndCloseAsync(Func<string, bool> affected)
    {
        var windows = Affected(affected).ToList();
        foreach (var window in windows.Where(w => w.IsDirty))
        {
            if (!await window.TrySaveAsync())
            {
                window.Activate(); // shows why it was not saved
                return false;
            }
        }

        foreach (var window in windows)
        {
            window.CloseWithoutAsking();
        }

        return true;
    }

    /// <summary>The windows of the current workspace whose document satisfies the test.</summary>
    private IEnumerable<EditorWindow> Affected(Func<string, bool> affected) =>
        _workspace.Current is { } session
            ? _windows.Where(w => ReferenceEquals(w.Scope, session.ProjectDocuments) && affected(w.Path)).Select(w => w.Window).ToList()
            : [];
}
