namespace Sniplake.ViewModels.Documents;

/// <summary>
/// The toolbar of the document list (new document, the folder's name, the filters and the density). It is drawn over the list and
/// the editor, not inside the list; its buttons are the ones of <see cref="List"/>.
/// </summary>
public sealed class DocumentListToolbarViewModel(DocumentListPaneViewModel list)
{
    public DocumentListPaneViewModel List { get; } = list;
}
