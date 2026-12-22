namespace Sniplake.ViewModels;

/// <summary>A document that an editor saved: the editor itself and the path of the document (relative to the projects folder).</summary>
public sealed class DocumentSavedEventArgs(object source, string path) : EventArgs
{
    public object Source { get; } = source;

    public string Path { get; } = path;
}
