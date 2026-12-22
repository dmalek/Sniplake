using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.ViewModels.Navigation;
using Sniplake.ViewModels.SidePanel;

namespace Sniplake.ViewModels.Layout;

/// <summary>
/// An entry of the View menu: a section of the form (search, templates, actions) or a card of the side panel. It is ticked
/// while that is shown; a click shows it (a card is also closed by a second click).
/// </summary>
public sealed class ViewMenuEntry : ObservableObject
{
    private readonly string _property;
    private readonly Func<bool> _isChecked;

    /// <summary>A line between two groups of entries; the view draws it as a separator and ignores everything else here.</summary>
    private ViewMenuEntry()
    {
        Title = string.Empty;
        Icon = string.Empty;
        Command = new RelayCommand(() => { });
        CommandParameter = this;
        _property = string.Empty;
        _isChecked = () => false;
        IsSeparator = true;
    }

    private ViewMenuEntry(string title, string icon, INotifyPropertyChanged source, string property, Func<bool> isChecked, ICommand command, object parameter)
    {
        Title = title;
        Icon = icon;
        Command = command;
        CommandParameter = parameter;
        _property = property;
        _isChecked = isChecked;
        source.PropertyChanged += OnSourceChanged;
    }

    public static ViewMenuEntry ForCard(SideCardViewModel card, SidePanelPaneViewModel panel) =>
        new(card.Title, card.Icon, card, nameof(SideCardViewModel.IsActive), () => card.IsActive, panel.ToggleCommand, card);

    public static ViewMenuEntry ForSection(NavigationItem item, NavigationPaneViewModel navigation) =>
        new(item.Title, item.Icon, item, nameof(NavigationItem.IsSelected), () => item.IsSelected, navigation.ActivateCommand, item);

    public static ViewMenuEntry Separator() => new();

    public bool IsSeparator { get; }

    public string Title { get; }

    /// <summary>Name of the icon (the same as on the navigation or the rail); the view maps it to a drawing.</summary>
    public string Icon { get; }

    public bool IsChecked => _isChecked();

    public ICommand Command { get; }

    /// <summary>The card or navigation item the command works on.</summary>
    public object CommandParameter { get; }

    private void OnSourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == _property)
        {
            OnPropertyChanged(nameof(IsChecked));
        }
    }
}
