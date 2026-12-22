namespace Sniplake.ViewModels.Editor;

/// <summary>
/// Which documents are open in their own editor windows. The scope says which workspace the path belongs to (e.g. its repository); a document is open in at most one window: asking for it again
/// brings that window to the front instead of opening a second editor on the same file.
/// </summary>
public sealed class OpenDocumentRegistry
{
    private readonly Dictionary<(object Scope, string Path), Action> _open = new(new KeyComparer());

    /// <summary>Records that the document is open in a window; <paramref name="activate"/> brings that window to the front. False when it is already open (nothing is recorded then).</summary>
    public bool TryRegister(object scope, string path, Action activate) => _open.TryAdd((scope, path), activate);

    /// <summary>Forgets a document whose window was closed (or whose editor now shows another document).</summary>
    public void Unregister(object scope, string path) => _open.Remove((scope, path));

    /// <summary>Brings the window of the document to the front; false when it is not open in one.</summary>
    public bool TryActivate(object scope, string path)
    {
        if (!_open.TryGetValue((scope, path), out var activate))
        {
            return false;
        }

        activate();
        return true;
    }

    public bool IsOpen(object scope, string path) => _open.ContainsKey((scope, path));

    private sealed class KeyComparer : IEqualityComparer<(object Scope, string Path)>
    {
        public bool Equals((object Scope, string Path) x, (object Scope, string Path) y) =>
            ReferenceEquals(x.Scope, y.Scope) && string.Equals(x.Path, y.Path, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((object Scope, string Path) key) =>
            HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Scope), StringComparer.OrdinalIgnoreCase.GetHashCode(key.Path));
    }
}
