using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Sniplake.Core.Localization;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Editor;

namespace Sniplake.Documents;

/// <summary>The status badges of the context menu of a document; the name of the status under the pointer (or else the current one) is shown under them.</summary>
public partial class StatusQuickBar : UserControl
{
    public StatusQuickBar()
    {
        InitializeComponent();
        PointerMoved += (_, e) => ShowCaption((e.Source as Visual)?.FindAncestorOfType<Button>()?.DataContext as StatusOption);
        PointerExited += (_, _) => ShowCaption(null);
        AttachedToVisualTree += (_, _) => ShowCaption(null);
    }

    private void ShowCaption(StatusOption? hovered)
    {
        var current = (DataContext as DocumentListPaneViewModel)?.Commands?.Editor.SelectedStatus;
        Caption.Text = (hovered ?? current)?.Label ?? Loc.T("status.menu");
    }

    // One click sets the status, and the menu closes.
    private void Badge_Click(object? sender, RoutedEventArgs e) =>
        (this.FindAncestorOfType<ContextMenu>() as ContextMenu)?.Close();
}
