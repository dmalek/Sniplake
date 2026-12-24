namespace Sniplake.ViewModels.Documents;

/// <summary>A row of the document list: a document (<see cref="DocumentItem"/>) or the header of a group (<see cref="DocumentGroupHeader"/>).</summary>
public abstract class DocumentRow
{
    /// <summary>Tells the row apart from the others when the list is read again (the path of a document, the name of a group).</summary>
    public abstract string Key { get; }

    /// <summary>Whether another row with the same <see cref="Key"/> shows exactly the same, so the old row can stay in the list.</summary>
    public abstract bool ShowsSameAs(DocumentRow other);
}
