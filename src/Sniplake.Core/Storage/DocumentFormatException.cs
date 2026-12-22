namespace Sniplake.Core.Storage;

/// <summary>A document file could not be parsed (e.g. invalid YAML header).</summary>
public sealed class DocumentFormatException : Exception
{
    public DocumentFormatException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
