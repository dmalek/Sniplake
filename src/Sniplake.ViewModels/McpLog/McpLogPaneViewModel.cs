using Sniplake.Core.Localization;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.McpLog;

/// <summary>
/// The request log as a page of the main window: it takes the place of the folders, the list and the editor while the AI log
/// section is chosen. The same log can be moved into a window of its own and back (see <see cref="IMcpLogWindowService"/>).
/// </summary>
public sealed class McpLogPaneViewModel : PaneViewModel
{
    public const string PaneId = "mcplog";

    private readonly NavigationPaneViewModel _navigation;
    private readonly IReadOnlyList<PaneViewModel> _hiddenWhileShown;
    private bool _isActive;

    public McpLogPaneViewModel(
        WorkspaceContext workspace, NavigationPaneViewModel navigation, IReadOnlyList<PaneViewModel> hiddenWhileShown,
        IDialogService dialogs, IMcpLogWindowService windows)
        : base(PaneId, Loc.T("tray.logs.mcp"), order: 7, width: null, minWidth: 560)
    {
        _navigation = navigation;
        _hiddenWhileShown = hiddenWhileShown;
        IsVisible = false;
        Log = new McpLogViewModel(workspace, dialogs, () =>
        {
            navigation.Select(MainSection.Projects);
            windows.Show();
        }, Loc.T("mcpLog.showInWindow"));
        _navigation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NavigationPaneViewModel.SelectedSection))
            {
                SetActive(_navigation.SelectedSection == MainSection.AiLog);
            }
        };
    }

    public McpLogViewModel Log { get; }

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
