using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.ViewModels.Layout;

namespace Sniplake.ViewModels.SidePanel;

/// <summary>The panel on the right of the document: one card at a time, chosen on the rail; hidden while no card is chosen.</summary>
public sealed partial class SidePanelPaneViewModel : PaneViewModel
{
    public SidePanelPaneViewModel(IEnumerable<SideCardViewModel> cards)
        : base(MainLayout.SidePanel, string.Empty, order: 9, width: 300, minWidth: 220)
    {
        Cards = new ObservableCollection<SideCardViewModel>(cards);
        IsVisible = false;
    }

    public ObservableCollection<SideCardViewModel> Cards { get; }

    public string CloseLabel { get; } = Sniplake.Core.Localization.Loc.T("main.sidePanelClose");

    public SideCardViewModel? ActiveCard => Cards.FirstOrDefault(card => card.IsActive);

    /// <summary>Shows the card, or closes the panel when it is the one shown already.</summary>
    [RelayCommand]
    private void Toggle(SideCardViewModel card)
    {
        if (card.IsActive)
        {
            Close();
            return;
        }

        foreach (var other in Cards)
        {
            other.IsActive = ReferenceEquals(other, card);
        }

        Title = card.Title;
        OnPropertyChanged(nameof(ActiveCard));
        IsVisible = true;
    }

    /// <summary>Shows the card (and the panel) without closing it when it is shown already.</summary>
    public void Show(SideCardViewModel card)
    {
        if (!card.IsActive)
        {
            Toggle(card);
        }
    }

    [RelayCommand]
    private void Close()
    {
        foreach (var card in Cards)
        {
            card.IsActive = false;
        }

        OnPropertyChanged(nameof(ActiveCard));
        IsVisible = false;
    }
}
