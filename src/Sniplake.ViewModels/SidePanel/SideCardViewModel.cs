using CommunityToolkit.Mvvm.ComponentModel;

namespace Sniplake.ViewModels.SidePanel;

/// <summary>One card of the side panel (properties, outline…); the rail has an icon for each.</summary>
public abstract partial class SideCardViewModel : ObservableObject
{
    protected SideCardViewModel(string id, string title, string icon)
    {
        Id = id;
        Title = title;
        Icon = icon;
    }

    public string Id { get; }

    public string Title { get; }

    /// <summary>Name of the icon; the view maps it to a drawing.</summary>
    public string Icon { get; }

    /// <summary>The card the panel shows now.</summary>
    [ObservableProperty]
    private bool _isActive;
}
