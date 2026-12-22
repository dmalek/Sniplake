using Sniplake.Core.Search;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Search;

/// <summary>Shows a search result in the main form: the section, the folder and the document in its list (which opens it in the editor).</summary>
public sealed class SearchResultOpener
{
    private readonly NavigationPaneViewModel _navigation;
    private readonly FolderTreePaneViewModel _folders;
    private readonly DocumentListPaneViewModel _documents;

    public SearchResultOpener(NavigationPaneViewModel navigation, FolderTreePaneViewModel folders, DocumentListPaneViewModel documents)
    {
        _navigation = navigation;
        _folders = folders;
        _documents = documents;
    }

    public async Task OpenAsync(SearchResult result)
    {
        if (result.Document is not { } document)
        {
            return;
        }

        _navigation.Select(MainSection.Projects);
        await _folders.RefreshAsync(); // the tree of the new section
        _folders.SelectDocumentFolder(document.FolderPath);
        await _documents.RefreshAsync();

        var path = document.RelativePath;
        if (path is null)
        {
            return;
        }

        if (Find(path) is null && _documents.StatusFilter.Length > 0)
        {
            // The filter of the list must not hide the document that was asked for.
            _documents.StatusFilter = string.Empty;
            await _documents.RefreshAsync();
        }

        _documents.SelectedItem = Find(path);
    }

    private DocumentItem? Find(string path) => _documents.Items.FirstOrDefault(item => item.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
}
