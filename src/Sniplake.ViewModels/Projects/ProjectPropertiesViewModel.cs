using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Projects;

/// <summary>One document kind in the project properties: whether the project uses it and how it is shown.</summary>
public sealed partial class KindRowViewModel : ObservableObject
{
    private readonly ProjectPropertiesViewModel _owner;

    internal KindRowViewModel(ProjectPropertiesViewModel owner, DocumentKind kind, ProjectInfo info)
    {
        _owner = owner;
        Kind = kind;
        var label = ProjectKinds.SettingOf(info, kind)?.Label;
        Title = string.IsNullOrWhiteSpace(label) ? Loc.T(DocumentKinds.LabelKey(kind)) : label;
        _purpose = ProjectKinds.OwnPurposeOf(info, kind) ?? Loc.T(DocumentKinds.LabelKey(kind) + ".desc");
        _icon = ProjectKinds.IconOf(info, kind);
        _color = ProjectKinds.ColorOf(info, kind);
    }

    public DocumentKind Kind { get; }

    public string Title { get; }

    /// <summary>What the kind is for (the project's own words, else the default one).</summary>
    [ObservableProperty]
    private string _purpose;

    /// <summary>The icon key and the <c>#RRGGBB</c> colour of the kind in this project.</summary>
    [ObservableProperty]
    private string _icon;

    [ObservableProperty]
    private string _color;

    /// <summary>Shows the description, icon and colour the project has for the kind now.</summary>
    internal void Refresh(ProjectInfo info)
    {
        Purpose = ProjectKinds.OwnPurposeOf(info, Kind) ?? Loc.T(DocumentKinds.LabelKey(Kind) + ".desc");
        Icon = ProjectKinds.IconOf(info, Kind);
        Color = ProjectKinds.ColorOf(info, Kind);
    }

    [ObservableProperty]
    private bool _isEnabled;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveUpCommand))]
    private bool _canMoveUp;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveDownCommand))]
    private bool _canMoveDown;

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => _owner.Move(this, -1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => _owner.Move(this, 1);
}

/// <summary>One document status in the project properties: Editing and Done are always on and cannot be switched off.</summary>
public sealed partial class StatusRowViewModel : ObservableObject
{
    internal StatusRowViewModel(DocumentStatus status, bool isOn)
    {
        Status = status;
        Label = DocumentStatusField.Label(status);
        Hint = Loc.T("status." + DocumentStatusField.Key(status) + ".hint");
        _isOn = isOn;
    }

    public DocumentStatus Status { get; }

    public string Label { get; }

    public string Hint { get; }

    public bool IsDraft => Status == DocumentStatus.Draft;

    public bool IsEditing => Status == DocumentStatus.Editing;

    public bool IsDone => Status == DocumentStatus.Done;

    public bool IsOut => Status == DocumentStatus.Out;

    public bool IsObsolete => Status == DocumentStatus.Obsolete;

    public bool CanToggle => !ProjectStatuses.IsRequired(Status);

    [ObservableProperty]
    private bool _isOn;
}

/// <summary>
/// The project properties dialog (name, description, document types, statuses, recycle bin and history); also shown when a project
/// is created. Nothing is saved here: <see cref="Build"/> gives the properties the person entered and the caller applies them.
/// </summary>
public sealed partial class ProjectPropertiesViewModel : ObservableObject
{
    private static readonly DocumentStatus[] NewProjectStatuses = [DocumentStatus.Editing, DocumentStatus.Done];

    private readonly ProjectInfo _initial;
    private readonly List<KindRowViewModel> _order;
    private readonly Dictionary<string, ProjectKindSetting> _kindSettings;

    public ProjectPropertiesViewModel(ProjectInfo initial, bool isNew)
    {
        _initial = initial;
        _kindSettings = new Dictionary<string, ProjectKindSetting>(initial.Kinds ?? [], StringComparer.OrdinalIgnoreCase);
        Title = Loc.T(isNew ? "menu.newProject" : "project.properties");
        _name = initial.Name;
        _description = initial.Description;
        _recycleBin = initial.RecycleBinEnabled;
        _history = initial.HistoryEnabled;

        _order = [.. ProjectKinds.InOrder(initial).Select(kind => new KindRowViewModel(this, kind, initial))];
        foreach (var row in _order)
        {
            // A new project starts with the usual kinds.
            row.IsEnabled = isNew ? DocumentKinds.ForNewProject.Contains(row.Kind) : ProjectKinds.IsEnabled(initial, row.Kind);
        }

        if (_order.Count > 0 && !_order.Any(row => row.IsEnabled))
        {
            _order[0].IsEnabled = true; // a project always has at least one kind
        }

        var on = isNew ? NewProjectStatuses : ProjectStatuses.EnabledOf(initial);
        Statuses = [.. ProjectStatuses.All.Select(status => new StatusRowViewModel(status, on.Contains(status)))];
        RefreshKinds();
    }

    public string Title { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAccept))]
    private string _name;

    [ObservableProperty]
    private string _description;

    [ObservableProperty]
    private bool _recycleBin;

    [ObservableProperty]
    private bool _history;

    /// <summary>The kinds the project uses, in their order (the ones that are off are chosen with <see cref="SetEnabledKinds"/>).</summary>
    public ObservableCollection<KindRowViewModel> VisibleKinds { get; } = [];

    /// <summary>Every kind of the catalog (the ones of the project first, in its order), for choosing which ones the project uses.</summary>
    public IReadOnlyList<KindRowViewModel> AllKinds => _order;

    public IReadOnlyList<StatusRowViewModel> Statuses { get; }

    public bool CanAccept => Name.Trim().Length > 0;

    // ---- Texts (the same keys as the Windows app) ----
    public string SectionGeneral { get; } = Loc.T("project.sectionGeneral");

    public string NameLabel { get; } = Loc.T("common.name");

    public string NameHint { get; } = Loc.T("project.nameHint");

    public string DescriptionLabel { get; } = Loc.T("project.description");

    public string KindsTitle { get; } = Loc.T("project.kinds");

    public string KindsHint { get; } = Loc.T("project.kindsHint");

    public string KindsPickLabel { get; } = Loc.T("project.kindsPick");

    public string StatusesTitle { get; } = Loc.T("project.statuses");

    public string StatusesHint { get; } = Loc.T("project.statusesHint");

    public string SafetyTitle { get; } = Loc.T("project.safety");

    public string SafetyHint { get; } = Loc.T("project.safetyHint");

    public string RecycleBinLabel { get; } = Loc.T("project.recycleBin");

    public string HistoryLabel { get; } = Loc.T("project.history");

    public string MoveUpLabel { get; } = Loc.T("project.kindMoveUp");

    public string MoveDownLabel { get; } = Loc.T("project.kindMoveDown");

    public string KindPropertiesLabel { get; } = Loc.T("menu.kindProperties");

    public string OkLabel { get; } = Loc.T("common.ok");

    public string CancelLabel { get; } = Loc.T("common.cancel");

    /// <summary>Turns on exactly the given kinds (at least one stays on: an empty choice changes nothing).</summary>
    public void SetEnabledKinds(IReadOnlyCollection<DocumentKind> kinds)
    {
        if (kinds.Count == 0)
        {
            return;
        }

        foreach (var row in _order)
        {
            row.IsEnabled = kinds.Contains(row.Kind);
        }

        RefreshKinds();
    }

    /// <summary>The properties of a type for its dialog: what the project has now, with the changes made in this dialog so far.</summary>
    public KindPropertiesViewModel CreateKindProperties(KindRowViewModel row) =>
        new(row.Kind, _initial with { Kinds = _kindSettings }, row.Title);

    /// <summary>
    /// Applies what was chosen for a type: the description, icon and colour are kept with the project, each one only when it differs
    /// from the default (so the default can change later). The row shows them at once; they are saved with the project.
    /// </summary>
    public void ApplyKindEdit(KindRowViewModel row, KindAppearanceEdit edit)
    {
        var defaults = DocumentKinds.Of(row.Kind);
        var icon = KindIcons.Normalize(edit.Icon);
        var color = KindColors.Normalize(edit.Color);
        var key = DocumentKinds.Key(row.Kind);
        _kindSettings[key] = (_kindSettings.GetValueOrDefault(key) ?? new ProjectKindSetting()) with
        {
            Purpose = ProjectKinds.CleanPurpose(edit.Purpose),
            Icon = icon is not null && !icon.Equals(defaults.Icon, StringComparison.Ordinal) ? icon : null,
            Color = color is not null && !color.Equals(defaults.Color, StringComparison.Ordinal) ? color : null,
        };
        row.Refresh(_initial with { Kinds = _kindSettings });
    }

    /// <summary>Moves a kind one place up or down among the kinds the project uses (the ones that are off keep their places).</summary>
    internal void Move(KindRowViewModel row, int delta)
    {
        var visible = _order.Where(r => r.IsEnabled).ToList();
        var target = visible.IndexOf(row) + delta;
        if (target < 0 || target >= visible.Count)
        {
            return;
        }

        var a = _order.IndexOf(row);
        var b = _order.IndexOf(visible[target]);
        (_order[a], _order[b]) = (_order[b], _order[a]);
        RefreshKinds();
    }

    private void RefreshKinds()
    {
        VisibleKinds.Clear();
        var visible = _order.Where(row => row.IsEnabled).ToList();
        for (var i = 0; i < visible.Count; i++)
        {
            visible[i].CanMoveUp = i > 0;
            visible[i].CanMoveDown = i < visible.Count - 1;
            VisibleKinds.Add(visible[i]);
        }
    }

    /// <summary>The properties entered: name trimmed, the kinds that are on, in order (the label, description, icon and colour of a kind are kept), the statuses and the two switches.</summary>
    public ProjectInfo Build()
    {
        // Only the kinds that are on are listed, in the order of the rows: the position in the list is the order.
        var kinds = ProjectKinds.Arrange(_kindSettings, _order.Where(row => row.IsEnabled).Select(row => row.Kind));

        return _initial with
        {
            Name = Name.Trim(),
            Description = Description.Trim(),
            Kinds = kinds,
            Statuses = ProjectStatuses.ToSetting(Statuses.Where(s => s.IsOn).Select(s => s.Status)),
            RecycleBin = RecycleBin,
            History = History,
        };
    }
}
