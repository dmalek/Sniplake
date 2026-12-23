using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Projects;

/// <summary>
/// The properties of a folder inside a project: a description and the colour of the folder icon.
/// Nothing is saved here: <see cref="Build"/> gives what was entered (the service cleans it).
/// </summary>
public sealed partial class FolderPropertiesViewModel : ObservableObject
{
    private bool _writingHex;

    public FolderPropertiesViewModel(string folderName, FolderInfo info)
    {
        FolderName = folderName;
        _description = info.Description ?? string.Empty;
        _color = KindColors.Normalize(info.Color) ?? FolderInfo.DefaultColor;
        _hexText = _color;
        Extra = info.Extra;
        Swatches = [.. KindPropertiesViewModel.Palette.Select(hex => new KindSwatchChoice(hex))];
        ShowChoice();
    }

    /// <summary>The name of the folder (shown in the preview).</summary>
    public string FolderName { get; }

    private Dictionary<string, System.Text.Json.JsonElement>? Extra { get; }

    public string Title { get; } = Loc.T("folderProps.title");

    public string DescriptionLabel { get; } = Loc.T("folderProps.description");

    public string DescriptionHint { get; } = Loc.T("folderProps.descriptionHint");

    public string ColorLabel { get; } = Loc.T("kindProps.color");

    public string ColorHint { get; } = Loc.T("kindProps.colorHint");

    public string ResetLabel { get; } = Loc.T("kindProps.reset");

    public string OkLabel { get; } = Loc.T("common.ok");

    public string CancelLabel { get; } = Loc.T("common.cancel");

    public int MaxDescriptionLength => FolderInfo.MaxDescriptionLength;

    public IReadOnlyList<KindSwatchChoice> Swatches { get; }

    [ObservableProperty]
    private string _description;

    [ObservableProperty]
    private string _color;

    /// <summary>What is typed in the colour box; it counts once it is a valid <c>#RRGGBB</c> (the # may be left out).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAccept))]
    private string _hexText;

    /// <summary>False while the typed colour is not a valid <c>#RRGGBB</c> yet.</summary>
    public bool CanAccept => KindColors.Normalize(WithHash(HexText)) is not null;

    private static string WithHash(string text) => text.Trim().StartsWith('#') ? text.Trim() : "#" + text.Trim();

    partial void OnHexTextChanged(string value)
    {
        if (!_writingHex && KindColors.Normalize(WithHash(value)) is { } color)
        {
            Color = color;
            ShowChoice();
        }
    }

    [RelayCommand]
    private void SelectColor(KindSwatchChoice choice) => SetColor(choice.Hex);

    /// <summary>Back to the defaults of the appearance (for now the colour; every appearance property added later belongs here). The description is text, not an appearance, and stays.</summary>
    [RelayCommand]
    private void Reset()
    {
        SetColor(FolderInfo.DefaultColor);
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
        foreach (var swatch in Swatches)
        {
            swatch.IsSelected = swatch.Hex.Equals(Color, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>What was entered; empty text and the defaults are dropped when the service cleans it.</summary>
    public FolderInfo Build() => new FolderInfo(Description, Color) { Extra = Extra };
}
