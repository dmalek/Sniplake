namespace Sniplake.Core.Storage;

/// <summary>The document's file was changed by someone else since it was loaded, so saving would overwrite that change.</summary>
public sealed class DocumentConflictException : IOException
{
    public DocumentConflictException(string relativePath)
        : base($"The document '{relativePath}' was changed outside the app since it was loaded.")
    {
        RelativePath = relativePath;
    }

    public string RelativePath { get; }
}
