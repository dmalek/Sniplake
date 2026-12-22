using CommunityToolkit.Mvvm.ComponentModel;

namespace Sniplake.ViewModels.Navigation;

/// <summary>One entry of the main navigation.</summary>
public sealed partial class NavigationItem : ObservableObject
{
    public NavigationItem(MainSection section, string title, string icon, string color, bool isAction = false)
    {
        Section = section;
        _title = title;
        Icon = icon;
        Color = color;
        IsAction = isAction;
    }

    public MainSection Section { get; }

    /// <summary>The name shown; it changes for the user entry, which carries the name of the person.</summary>
    [ObservableProperty]
    private string _title;

    /// <summary>Name of the icon; the view maps it to a drawing.</summary>
    public string Icon { get; }

    /// <summary>Accent of the icon as #RRGGBB; its tile is the same colour, faint.</summary>
    public string Color { get; }

    /// <summary>An action opens a dialog and is never the selected section.</summary>
    public bool IsAction { get; }

    [ObservableProperty]
    private bool _isSelected;
}
