using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Projects;

/// <summary>What the person chose for a document kind: the description (null or empty = the default), the icon key and the colour (#RRGGBB).</summary>
public sealed record KindAppearanceEdit(string? Purpose, string Icon, string Color);

/// <summary>An icon the kind can have; selected when it is the one chosen.</summary>
public sealed partial class KindIconChoice : ObservableObject
{
    internal KindIconChoice(string key) => Key = key;

    public string Key { get; }

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>A colour of the palette; selected when it is the one chosen.</summary>
public sealed partial class KindSwatchChoice : ObservableObject
{
    internal KindSwatchChoice(string hex) => Hex = hex;

    public string Hex { get; }

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>
/// The properties of a document kind in a project: description, icon and colour. The name is shown but cannot be changed (it is the
/// translated name of the kind). Nothing is saved here: <see cref="Build"/> gives what was chosen.
/// </summary>
public sealed partial class KindPropertiesViewModel : ObservableObject
{
    internal static readonly string[] Palette =
    [
        "#1F9D55", "#2F7CF6", "#7C5CFC", "#F08A24", "#D6409F", "#0EA5A4",
        "#64748B", "#E11D48", "#EAB308", "#0891B2", "#16A34A", "#9333EA",
    ];

    private readonly DocumentKind _kind;
    private bool _writingHex;

    public KindPropertiesViewModel(DocumentKind kind, ProjectInfo info, string kindName)
    {
        _kind = kind;
        Name = kindName;
        _purpose = ProjectKinds.OwnPurposeOf(info, kind) ?? string.Empty;
        PurposePlaceholder = Loc.T(DocumentKinds.LabelKey(kind) + ".desc"); // what an empty description stands for
        _icon = ProjectKinds.IconOf(info, kind);
        _color = ProjectKinds.ColorOf(info, kind);
        _hexText = _color;
        Icons = [.. KindIcons.All.Select(key => new KindIconChoice(key))];
        Swatches = [.. Palette.Select(hex => new KindSwatchChoice(hex))];
        ShowChoice();
    }

    public string Title { get; } = Loc.T("kindProps.title");

    /// <summary>The translated (or the project's own) name of the kind; read only.</summary>
    public string Name { get; }

    public string NameHint { get; } = Loc.T("kindProps.nameHint");

    public string PurposeLabel { get; } = Loc.T("kindProps.purpose");

    public string PurposeHint { get; } = Loc.T("kindProps.purposeHint");

    public string PurposePlaceholder { get; }

    public string IconLabel { get; } = Loc.T("kindProps.icon");

    public string ColorLabel { get; } = Loc.T("kindProps.color");

    public string ColorHint { get; } = Loc.T("kindProps.colorHint");

    public string ResetLabel { get; } = Loc.T("kindProps.reset");

    public string OkLabel { get; } = Loc.T("common.ok");

    public string CancelLabel { get; } = Loc.T("common.cancel");

    public int MaxPurposeLength => ProjectKinds.MaxPurposeLength;

    public IReadOnlyList<KindIconChoice> Icons { get; }

    public IReadOnlyList<KindSwatchChoice> Swatches { get; }

    [ObservableProperty]
    private string _purpose;

    /// <summary>The chosen icon key and colour (<c>#RRGGBB</c>); the preview shows them.</summary>
    [ObservableProperty]
    private string _icon;

    [ObservableProperty]
    private string _color;

    /// <summary>What is typed in the colour box; it counts once it is a valid <c>#RRGGBB</c> (the # may be left out).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAccept))]
    private string _hexText;

    /// <summary>False while the typed colour is not a valid <c>#RRGGBB</c> yet.</summary>
    public bool CanAccept => KindColors.Normalize(HexText.Trim().StartsWith('#') ? HexText.Trim() : "#" + HexText.Trim()) is not null;

    partial void OnHexTextChanged(string value)
    {
        if (_writingHex)
        {
            return;
        }

        var text = value.Trim();
        if (KindColors.Normalize(text.StartsWith('#') ? text : "#" + text) is { } color)
        {
            Color = color;
            ShowChoice();
        }
    }

    /// <summary>Chooses an icon of the list.</summary>
    [RelayCommand]
    private void SelectIcon(KindIconChoice choice)
    {
        Icon = choice.Key;
        ShowChoice();
    }

    /// <summary>Chooses a colour of the palette (it is written in the colour box too).</summary>
    [RelayCommand]
    private void SelectColor(KindSwatchChoice choice) => SetColor(choice.Hex);

    /// <summary>Back to the defaults of the kind: no own description, the default icon and colour.</summary>
    [RelayCommand]
    private void Reset()
    {
        var defaults = DocumentKinds.Of(_kind);
        Purpose = string.Empty;
        Icon = defaults.Icon;
        SetColor(defaults.Color);
    }

    private void SetColor(string hex)
    {
        Color = hex;
        _writingHex = true;
        HexText = hex;
        _writingHex = false;
        ShowChoice();
    }

    private void ShowChoice()
    {
        foreach (var icon in Icons)
        {
            icon.IsSelected = icon.Key.Equals(Icon, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var swatch in Swatches)
        {
            swatch.IsSelected = swatch.Hex.Equals(Color, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>What was chosen; the description is kept as typed (the service cleans it and drops what equals the default).</summary>
    public KindAppearanceEdit Build() => new(Purpose, Icon, Color);
}
