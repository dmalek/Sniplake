using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Sniplake.ViewModels.Layout;

namespace Sniplake.Controls;

/// <summary>
/// Lays panes out left to right with a splitter between them. It knows nothing about what a pane is: the view of each
/// pane comes from the DataTemplate registered for its ViewModel type (App.axaml). A pane that is not visible takes no room.
/// A pane can have a toolbar (<see cref="PaneViewModel.Toolbar"/>): it gets a row of its own above the pane and the panes up
/// to <see cref="PaneViewModel.ToolbarSpanToId"/>, while every other pane takes the height of both rows.
/// </summary>
public sealed class PaneHost : Grid
{
    public static readonly StyledProperty<IEnumerable<PaneViewModel>?> PanesProperty =
        AvaloniaProperty.Register<PaneHost, IEnumerable<PaneViewModel>?>(nameof(Panes));

    private sealed record Slot(PaneViewModel Pane, ColumnDefinition Column, Control Content, GridSplitter? Splitter, ColumnDefinition? SplitterColumn);

    private sealed record ToolbarSlot(PaneViewModel Pane, Control Content);

    private readonly List<Slot> _slots = [];
    private readonly List<ToolbarSlot> _toolbars = [];
    private INotifyCollectionChanged? _observed;
    private readonly Dictionary<string, double> _savedWidths = [];

    /// <summary>Raised when the user has dragged a splitter; the argument holds the widths of all resizable panes by pane id.</summary>
    public event Action<IReadOnlyDictionary<string, double>>? WidthsChanged;

    /// <summary>Gives the panes the widths the user chose earlier (by pane id); applied at once and whenever the panes are laid out again.</summary>
    public void SetSavedWidths(IReadOnlyDictionary<string, double>? widths)
    {
        _savedWidths.Clear();
        foreach (var (id, width) in widths ?? new Dictionary<string, double>())
        {
            if (width > 0)
                _savedWidths[id] = width;
        }

        foreach (var slot in _slots.Where(slot => slot.Pane.IsVisible))
            slot.Column.Width = TargetWidth(slot.Pane);
    }

    private GridLength TargetWidth(PaneViewModel pane)
    {
        if (pane.Width is not { } width)
            return GridLength.Star;
        return pane.IsResizable && _savedWidths.TryGetValue(pane.Id, out var saved) ? new GridLength(Math.Max(saved, pane.MinWidth)) : new GridLength(width);
    }

    private void OnSplitterDragCompleted()
    {
        foreach (var slot in _slots.Where(slot => slot.Pane.IsVisible && slot.Pane.IsResizable && slot.Pane.Width is not null))
        {
            if (slot.Column.Width.IsAbsolute && slot.Column.Width.Value > 0)
                _savedWidths[slot.Pane.Id] = slot.Column.Width.Value;
        }

        WidthsChanged?.Invoke(new Dictionary<string, double>(_savedWidths));
    }

    static PaneHost() => PanesProperty.Changed.AddClassHandler<PaneHost>((host, _) => host.Rebuild());

    public IEnumerable<PaneViewModel>? Panes
    {
        get => GetValue(PanesProperty);
        set => SetValue(PanesProperty, value);
    }

    private void Rebuild()
    {
        if (_observed is not null)
        {
            _observed.CollectionChanged -= OnPanesChanged;
        }

        foreach (var slot in _slots)
        {
            slot.Pane.PropertyChanged -= OnPaneChanged;
        }

        _slots.Clear();
        _toolbars.Clear();
        _observed = Panes as INotifyCollectionChanged;
        if (_observed is not null)
        {
            _observed.CollectionChanged += OnPanesChanged;
        }

        Children.Clear();
        ColumnDefinitions.Clear();
        RowDefinitions.Clear();
        RowDefinitions.Add(new RowDefinition(GridLength.Auto)); // the toolbars
        RowDefinitions.Add(new RowDefinition(GridLength.Star));

        var column = 0;
        foreach (var pane in (Panes ?? []).OrderBy(pane => pane.Order))
        {
            ColumnDefinition? splitterColumn = null;
            GridSplitter? splitter = null;
            if (pane.HasSplitter && column > 0)
            {
                splitterColumn = new ColumnDefinition(GridLength.Auto);
                ColumnDefinitions.Add(splitterColumn);
                splitter = new GridSplitter { Classes = { "pane" }, ResizeDirection = GridResizeDirection.Columns, [Grid.ColumnProperty] = column, [Grid.RowSpanProperty] = 2 };
                splitter.DragCompleted += (_, _) => OnSplitterDragCompleted();
                Children.Add(splitter);
                column++;
            }

            var paneColumn = new ColumnDefinition(TargetWidth(pane)) { MinWidth = pane.MinWidth };
            ColumnDefinitions.Add(paneColumn);
            var content = new ContentControl { Content = pane, [Grid.ColumnProperty] = column, [Grid.RowSpanProperty] = 2 };
            Children.Add(content);
            column++;

            _slots.Add(new Slot(pane, paneColumn, content, splitter, splitterColumn));
            pane.PropertyChanged += OnPaneChanged;
        }

        PlaceToolbars();
        UpdateVisibility();
    }

    /// <summary>
    /// Puts each toolbar in the first row over the columns from its pane to the last pane it reaches. The panes and splitters under
    /// it start in the second row; all others take both rows.
    /// </summary>
    private void PlaceToolbars()
    {
        foreach (var owner in _slots.Where(slot => slot.Pane.Toolbar is not null))
        {
            var first = Grid.GetColumn(owner.Content);
            var last = _slots.FirstOrDefault(slot => slot.Pane.Id == owner.Pane.ToolbarSpanToId) is { } end ? Grid.GetColumn(end.Content) : first;
            var content = new ContentControl { Content = owner.Pane.Toolbar, [Grid.ColumnProperty] = first, [Grid.ColumnSpanProperty] = last - first + 1 };
            Children.Add(content);
            _toolbars.Add(new ToolbarSlot(owner.Pane, content));

            foreach (var under in _slots)
            {
                var column = Grid.GetColumn(under.Content);
                if (column >= first && column <= last)
                {
                    SetUnderToolbar(under.Content);
                }
            }

            foreach (var splitter in _slots.Select(slot => slot.Splitter).OfType<GridSplitter>().Where(splitter => Grid.GetColumn(splitter) > first && Grid.GetColumn(splitter) <= last))
            {
                SetUnderToolbar(splitter);
            }
        }
    }

    private static void SetUnderToolbar(Control control)
    {
        Grid.SetRow(control, 1);
        Grid.SetRowSpan(control, 1);
    }

    /// <summary>A hidden pane gets no width (and no splitter); it gets its own width back when it is shown again.</summary>
    private void UpdateVisibility()
    {
        var anyVisibleBefore = false;
        PaneViewModel? previous = null; // the last visible pane before the one being looked at
        foreach (var slot in _slots)
        {
            var visible = slot.Pane.IsVisible;
            slot.Content.IsVisible = visible;
            slot.Column.MinWidth = visible ? slot.Pane.MinWidth : 0;
            if (!visible)
            {
                slot.Column.Width = new GridLength(0);
            }
            else if (slot.Column.Width.Value == 0 && slot.Column.Width.GridUnitType == GridUnitType.Pixel)
            {
                slot.Column.Width = TargetWidth(slot.Pane);
            }

            if (slot.Splitter is not null)
            {
                slot.Splitter.IsVisible = visible && anyVisibleBefore;
                slot.Splitter.IsEnabled = previous?.IsResizable ?? true; // dragging it would resize the pane before it
            }

            anyVisibleBefore |= visible;
            if (visible)
            {
                previous = slot.Pane;
            }
        }

        foreach (var toolbar in _toolbars)
        {
            toolbar.Content.IsVisible = toolbar.Pane.IsVisible;
        }
    }

    private void OnPaneChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PaneViewModel.IsVisible) or nameof(PaneViewModel.IsResizable) or nameof(PaneViewModel.Width) or nameof(PaneViewModel.MinWidth))
        {
            // A pane that changed its width (the navigation going to a rail and back) gets it at once, whatever the splitter had made of it.
            if (sender is PaneViewModel pane && e.PropertyName is nameof(PaneViewModel.Width) or nameof(PaneViewModel.MinWidth) or nameof(PaneViewModel.IsResizable) && _slots.FirstOrDefault(slot => ReferenceEquals(slot.Pane, pane)) is { } slot && pane.IsVisible)
            {
                slot.Column.MinWidth = pane.MinWidth;
                slot.Column.Width = TargetWidth(pane);
            }

            UpdateVisibility();
        }
    }

    private void OnPanesChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();
}
