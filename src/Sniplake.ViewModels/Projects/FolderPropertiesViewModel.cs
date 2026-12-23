using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Projects;

/// <summary>
/// The properties of a folder inside a project: a description, the icon and its colour.
/// Nothing is saved here: <see cref="Build"/> gives what was entered (the service cleans it).
/// </summary>
public sealed partial class FolderPropertiesViewModel : ObservableObject
{
    public FolderPropertiesViewModel(string folderName, FolderInfo info)
    {
        FolderName = folderName;
        _description = info.Description ?? string.Empty;
        _color = KindColors.Normalize(info.Color) ?? FolderInfo.DefaultColor;
        _icon = FolderIcons.Normalize(info.Icon) ?? FolderInfo.DefaultIcon;
        Extra = info.Extra;
        Icons = [.. FolderIcons.All.Select(key => new KindIconChoice(key))];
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

    public string ResetLabel { get; } = Loc.T("kindProps.reset");

    public string OkLabel { get; } = Loc.T("common.ok");

    public string CancelLabel { get; } = Loc.T("common.cancel");

    public int MaxDescriptionLength => FolderInfo.MaxDescriptionLength;

    public string IconLabel { get; } = Loc.T("kindProps.icon");

    public IReadOnlyList<KindIconChoice> Icons { get; }

    public IReadOnlyList<KindSwatchChoice> Swatches { get; }

    [ObservableProperty]
    private string _description;

    /// <summary>The chosen icon key; the preview shows it.</summary>
    [ObservableProperty]
    private string _icon;

    [ObservableProperty]
    private string _color;

    [RelayCommand]
    private void SelectColor(KindSwatchChoice choice) => SetColor(choice.Hex);

    /// <summary>Chooses an icon of the list.</summary>
    [RelayCommand]
    private void SelectIcon(KindIconChoice choice)
    {
        Icon = choice.Key;
        ShowChoice();
    }

    /// <summary>Back to the defaults of the appearance (the icon and the colour; every appearance property added later belongs here). The description is text, not an appearance, and stays.</summary>
    [RelayCommand]
    private void Reset()
    {
        Icon = FolderInfo.DefaultIcon;
        SetColor(FolderInfo.DefaultColor);
    }

    private void SetColor(string hex)
    {
        Color = hex;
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

    /// <summary>What was entered; empty text and the defaults are dropped when the service cleans it.</summary>
    public FolderInfo Build() => new FolderInfo(Description, Color, Icon.Equals(FolderInfo.DefaultIcon, StringComparison.Ordinal) ? null : Icon) { Extra = Extra };
}
