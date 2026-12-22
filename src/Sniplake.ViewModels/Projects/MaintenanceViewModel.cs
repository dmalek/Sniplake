using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Sniplake.Core.Localization;

namespace Sniplake.ViewModels.Projects;

/// <summary>One thing maintenance offers to remove (a document or a bin item).</summary>
public sealed class MaintenanceItemRow : ObservableObject
{
    private bool _isChecked;

    public MaintenanceItemRow(string label, string detail, string path, object? tag, bool isChecked)
    {
        Label = label;
        Detail = detail;
        Path = path;
        Tag = tag;
        _isChecked = isChecked;
    }

    public string Label { get; }

    public string Detail { get; }

    /// <summary>Where it lives (shown as a tooltip).</summary>
    public string Path { get; }

    /// <summary>What the caller attached to the row (the candidate item).</summary>
    public object? Tag { get; }

    public bool IsChecked
    {
        get => _isChecked;
        set => SetProperty(ref _isChecked, value);
    }
}

/// <summary>A category of the maintenance dialog: a tick for all of its items, a number of days and the list of items.</summary>
public sealed class MaintenanceRow : ObservableObject
{
    private int _days;
    private bool _isExpanded;
    private bool _updating;

    public MaintenanceRow(object key, string title, string hint, bool canEditDays, int days)
    {
        Key = key;
        Title = title;
        Hint = hint;
        CanEditDays = canEditDays;
        _days = days;
        Items.CollectionChanged += (_, _) => RaiseItemsChanged();
    }

    /// <summary>The caller's identity of the row (its category).</summary>
    public object Key { get; }

    public string Title { get; }

    public string Hint { get; }

    public bool CanEditDays { get; }

    public ObservableCollection<MaintenanceItemRow> Items { get; } = [];

    /// <summary>Raised when the number of days is changed, so the caller can look for the items again.</summary>
    public event EventHandler? DaysChanged;

    /// <summary>Raised when the ticks or the items change.</summary>
    public event EventHandler? SelectionChanged;

    public int Days
    {
        get => _days;
        set
        {
            var clamped = Math.Clamp(value, 0, 36500);
            if (SetProperty(ref _days, clamped))
            {
                DaysChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    public bool HasItems => Items.Count > 0;

    public bool IsEmpty => Items.Count == 0;

    public string CountText => Loc.F("maintenance.count", Items.Count);

    /// <summary>Ticks every item of the category, or none; true when all of them are ticked.</summary>
    public bool IsChecked
    {
        get => Items.Count > 0 && Items.All(i => i.IsChecked);
        set
        {
            _updating = true;
            foreach (var item in Items)
            {
                item.IsChecked = value;
            }

            _updating = false;
            OnPropertyChanged();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public IEnumerable<MaintenanceItemRow> Selected => Items.Where(i => i.IsChecked);

    /// <summary>Replaces the items (after the days changed); each keeps the tick it was made with.</summary>
    public void SetItems(IEnumerable<MaintenanceItemRow> items)
    {
        foreach (var old in Items)
        {
            old.PropertyChanged -= OnItemChanged;
        }

        _updating = true; // one notification for the whole replacement, not one per item
        Items.Clear();
        foreach (var item in items)
        {
            item.PropertyChanged += OnItemChanged;
            Items.Add(item);
        }

        _updating = false;
        RaiseItemsChanged();
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_updating)
        {
            return;
        }

        OnPropertyChanged(nameof(IsChecked));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RaiseItemsChanged()
    {
        if (_updating)
        {
            return;
        }

        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsChecked));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// The maintenance dialog: categories with a tick, a number of days and a list of what would go. It only asks; the caller removes
/// what is ticked (and confirms anything that cannot be undone).
/// </summary>
public sealed partial class MaintenanceViewModel : ObservableObject
{
    private readonly Func<MaintenanceRow, Task>? _reload;
    private readonly bool _binEnabled;

    [ObservableProperty]
    private bool _permanentChecked;

    [ObservableProperty]
    private string _selectedText = string.Empty;

    [ObservableProperty]
    private bool _canRun;

    /// <param name="reload">Looks for the items of a row again after its days changed.</param>
    /// <param name="binEnabled">False when the project has no recycle bin, so documents are always deleted for good.</param>
    public MaintenanceViewModel(string hint, IReadOnlyList<MaintenanceRow> rows, Func<MaintenanceRow, Task>? reload, bool binEnabled)
    {
        Hint = hint;
        Rows = rows;
        _reload = reload;
        _binEnabled = binEnabled;

        foreach (var row in rows)
        {
            row.SelectionChanged += (_, _) => UpdateSelected();
            row.DaysChanged += async (_, _) => await ReloadAsync(row);
        }

        UpdateSelected();
    }

    public string Title { get; } = Loc.T("maintenance.title");

    public string Hint { get; }

    public IReadOnlyList<MaintenanceRow> Rows { get; }

    public string OlderThanLabel { get; } = Loc.T("maintenance.olderThan");

    public string DaysLabel { get; } = Loc.T("maintenance.days");

    public string NoneLabel { get; } = Loc.T("maintenance.none");

    public string PermanentLabel { get; } = Loc.T("maintenance.permanent");

    public string NoBinLabel { get; } = Loc.T("maintenance.noBin");

    public string RunLabel { get; } = Loc.T("maintenance.run");

    public string CancelLabel { get; } = Loc.T("common.cancel");

    /// <summary>The "delete for good" tick is offered only where there is a bin to move the documents to.</summary>
    public bool ShowPermanent => _binEnabled;

    public bool ShowNoBin => !_binEnabled;

    /// <summary>Whether documents are deleted for good (also when the project has no bin).</summary>
    public bool Permanent => !_binEnabled || PermanentChecked;

    private async Task ReloadAsync(MaintenanceRow row)
    {
        if (_reload is not null)
        {
            await _reload(row);
        }
    }

    private void UpdateSelected()
    {
        var count = Rows.Sum(r => r.Selected.Count());
        SelectedText = Loc.F("maintenance.selected", count);
        CanRun = count > 0;
    }
}
