using CommunityToolkit.Mvvm.ComponentModel;

namespace Sniplake.ViewModels.Layout;

/// <summary>
/// One area of the main form (a component). The form lays the panes out left to right by <see cref="Order"/>; it knows
/// nothing about what a pane is. To move or resize an area, change these values (see <see cref="MainLayout"/>).
/// </summary>
public abstract partial class PaneViewModel : ObservableObject
{
    protected PaneViewModel(string id, string title, int order, double? width = null, double minWidth = 150)
    {
        Id = id;
        _title = title;
        Order = order;
        _width = width;
        _minWidth = minWidth;
    }

    public string Id { get; }

    [ObservableProperty]
    private string _title;

    /// <summary>Position from the left; the lowest comes first.</summary>
    public int Order { get; }

    private double? _width;
    private double _minWidth;

    /// <summary>Starting width in pixels; null = takes the space that is left. A pane may change it (the navigation collapses to a rail); the form follows.</summary>
    public double? Width
    {
        get => _width;
        protected set => SetProperty(ref _width, value);
    }

    public double MinWidth
    {
        get => _minWidth;
        protected set => SetProperty(ref _minWidth, value);
    }

    /// <summary>Whether the form leaves a splitter between this pane and the visible ones before it.</summary>
    public bool HasSplitter { get; protected init; } = true;

    /// <summary>
    /// A toolbar of this pane that the form draws in a row of its own above the pane and the panes up to <see cref="ToolbarSpanToId"/>
    /// (the panes under it start below it), like the toolbar of the list in the Windows app. Null: the pane has no such toolbar.
    /// The toolbar is shown while the pane is.
    /// </summary>
    public virtual object? Toolbar => null;

    /// <summary>The id of the last pane the toolbar reaches over; null: only this pane.</summary>
    public string? ToolbarSpanToId { get; protected init; }

    /// <summary>Whether the splitter after this pane can be dragged; a pane that has a fixed width (the navigation as a rail) turns it off.</summary>
    [ObservableProperty]
    private bool _isResizable = true;

    /// <summary>A hidden pane takes no room; the form shows it again when this turns true.</summary>
    [ObservableProperty]
    private bool _isVisible = true;
}
