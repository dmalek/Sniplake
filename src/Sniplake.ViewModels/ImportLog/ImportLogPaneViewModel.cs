using Sniplake.Core.Localization;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.ImportLog;

/// <summary>
/// The import log as a page of the main window: it takes the place of the folders, the list and the editor while the import log
/// section is chosen. The same log can be moved into a window of its own and back (see <see cref="IImportLogWindowService"/>).
/// </summary>
public sealed class ImportLogPaneViewModel : PaneViewModel
{
    public const string PaneId = "importlog";

    private readonly NavigationPaneViewModel _navigation;
    private readonly IReadOnlyList<PaneViewModel> _hiddenWhileShown;
    private bool _isActive;

    public ImportLogPaneViewModel(
        WorkspaceContext workspace, NavigationPaneViewModel navigation, IReadOnlyList<PaneViewModel> hiddenWhileShown,
        IDialogService dialogs, IImportLogWindowService windows)
        : base(PaneId, Loc.T("importLog.title"), order: 8, width: null, minWidth: 560)
    {
        _navigation = navigation;
        _hiddenWhileShown = hiddenWhileShown;
        IsVisible = false;
        Log = new ImportLogViewModel(workspace, dialogs, () =>
        {
            navigation.Select(MainSection.Projects);
            windows.Show();
        }, Loc.T("mcpLog.showInWindow"));
        _navigation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NavigationPaneViewModel.SelectedSection))
            {
                SetActive(_navigation.SelectedSection == MainSection.ImportLog);
            }
        };
    }

    public ImportLogViewModel Log { get; }

    private void SetActive(bool active)
    {
        if (active == _isActive)
        {
            return;
        }

        _isActive = active;
        if (active)
        {
            PageHiding.Hide(this, _hiddenWhileShown);
            IsVisible = true;
        }
        else
        {
            IsVisible = false;
            PageHiding.Restore(this, _hiddenWhileShown);
        }

        Log.IsActive = active;
    }
}
