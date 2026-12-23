using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Projects;

namespace Sniplake.Dialogs;

/// <summary>
/// The properties of a folder inside a project (name, description, icon and colour). Closes with what was entered, or null when
/// cancelled; nothing is saved here.
/// </summary>
public partial class FolderPropertiesWindow : Window
{
    public FolderPropertiesWindow() => InitializeComponent();

    public FolderPropertiesWindow(FolderPropertiesViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private FolderPropertiesViewModel ViewModel => (FolderPropertiesViewModel)DataContext!;

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.CanAccept)
        {
            Close(ViewModel.Build());
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}
