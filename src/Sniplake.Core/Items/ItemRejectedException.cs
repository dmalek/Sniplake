namespace Sniplake.Core.Items;

/// <summary>Why a new item was refused.</summary>
public enum ItemRejection
{
    /// <summary>Title, text, tag or field value is not acceptable.</summary>
    InvalidInput,

    /// <summary>The text looks like it holds a secret.</summary>
    SecretFound,

    /// <summary>The template does not exist.</summary>
    TemplateNotFound,

    /// <summary>The template is structured and has no content place, so the text must be the complete document.</summary>
    TemplateNeedsComplete,

    /// <summary>The destination folder does not exist.</summary>
    FolderMissing,

    /// <summary>The file could not be written.</summary>
    FileAccess,
}

/// <summary>
/// A new item was refused. The message is written for the person or assistant who asked (and never names a physical path),
/// so a caller can show it as it is; <see cref="Reason"/> lets a caller that has wording of its own (an MCP tool naming
/// itself) replace it.
/// </summary>
public sealed class ItemRejectedException : Exception
{
    public ItemRejectedException(ItemRejection reason, string message)
        : base(message)
    {
        Reason = reason;
    }

    public ItemRejection Reason { get; }
}
