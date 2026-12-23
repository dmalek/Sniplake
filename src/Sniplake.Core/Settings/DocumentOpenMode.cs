namespace Sniplake.Core.Settings;

/// <summary>Which mode a document opens in when the user moves to it.</summary>
public enum DocumentOpenMode
{
    /// <summary>No default: the mode last chosen stays when moving to another document.</summary>
    NotSet,

    /// <summary>Every document opens for editing; switching to preview lasts only until the next document.</summary>
    Edit,

    /// <summary>Every document opens as the rendered preview; switching to editing lasts only until the next document.</summary>
    Preview,

    /// <summary>Every document opens in the preview with editing by blocks on (inline editing); a switch by hand lasts only until the next document.</summary>
    BlockEdit,
}
