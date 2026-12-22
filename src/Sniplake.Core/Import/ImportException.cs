namespace Sniplake.Core.Import;

/// <summary>Why a file could not be imported (apart from the rules every new item must meet, see <see cref="Items.ItemRejection"/>).</summary>
public enum ImportFailure
{
    /// <summary>The path is not absolute.</summary>
    NotAbsolutePath,

    /// <summary>The file does not exist (or cannot be reached).</summary>
    FileNotFound,

    /// <summary>The path leads to a folder or something else than a file.</summary>
    NotAFile,

    /// <summary>No converter handles the file's extension.</summary>
    UnsupportedFormat,

    /// <summary>The file is larger than the limit.</summary>
    TooLarge,

    /// <summary>The file could not be read.</summary>
    ReadFailed,

    /// <summary>The content is not a text document (not UTF-8, binary) or its header is not valid.</summary>
    InvalidDocument,

    /// <summary>The destination folder is missing.</summary>
    FolderMissing,

    /// <summary>The new item was refused (secret, template, field, tag...); the message says why.</summary>
    Rejected,
}

/// <summary>A file was not imported. The message is safe to show: it never names a physical path.</summary>
public sealed class ImportException : Exception
{
    public ImportException(ImportFailure failure, string message)
        : base(message)
    {
        Failure = failure;
    }

    public ImportFailure Failure { get; }
}
