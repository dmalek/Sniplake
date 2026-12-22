namespace Sniplake.ViewModels.Layout;

/// <summary>Stands in for a component that is not built yet; it only shows the name of its area.</summary>
public sealed class PlaceholderPaneViewModel : PaneViewModel
{
    public PlaceholderPaneViewModel(string id, string title, int order, double? width = null, double minWidth = 150)
        : base(id, title, order, width, minWidth)
    {
    }
}
