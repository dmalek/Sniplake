using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.ViewModels.Layout;

namespace Sniplake.ViewModels.SidePanel;

/// <summary>The narrow strip of icons at the right edge; it is always there and chooses the card of the side panel.</summary>
public sealed partial class SideRailPaneViewModel : PaneViewModel
{
    private readonly SidePanelPaneViewModel _panel;

    public SideRailPaneViewModel(SidePanelPaneViewModel panel)
        : base(MainLayout.SideRail, string.Empty, order: 10, width: 48, minWidth: 48)
    {
        _panel = panel;
        HasSplitter = false;
    }

    public ObservableCollection<SideCardViewModel> Cards => _panel.Cards;

    [RelayCommand]
    private void Toggle(SideCardViewModel card) => _panel.ToggleCommand.Execute(card);
}
