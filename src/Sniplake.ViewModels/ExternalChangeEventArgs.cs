namespace Sniplake.ViewModels;

/// <summary>Files changed by another program; <see cref="Documents"/> is null when a folder changed and any document may be affected.</summary>
public sealed class ExternalChangeEventArgs(IReadOnlyList<string>? documents) : EventArgs
{
    public IReadOnlyList<string>? Documents { get; } = documents;

    public bool Affects(string? path) =>
        path is not null && (Documents is null || Documents.Contains(path, StringComparer.OrdinalIgnoreCase));
}
