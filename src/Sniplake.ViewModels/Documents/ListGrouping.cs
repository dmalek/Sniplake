namespace Sniplake.ViewModels.Documents;

/// <summary>How the list of documents is grouped (the value is kept in the settings as a number, like in the Windows app).</summary>
public enum ListGrouping
{
    /// <summary>One flat list.</summary>
    None = 0,

    /// <summary>A group per document type, in the order of the project's settings.</summary>
    Kind = 1,

    /// <summary>A group per status (editing, draft, done, out, obsolete).</summary>
    Status = 2,
}
