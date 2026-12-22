using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.Folders;

namespace Sniplake.Dialogs;

/// <summary>
/// Where a moved folder or document goes (a rail of entries and the folder tree of the chosen one). Closes with the chosen
/// folder, or null when cancelled; nothing is moved here.
/// </summary>
public partial class DestinationPickerWindow : Window
{
    public DestinationPickerWindow() => InitializeComponent();

    public DestinationPickerWindow(DestinationPickerViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private DestinationPickerViewModel ViewModel => (DestinationPickerViewModel)DataContext!;

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.CanAccept)
        {
            Close(ViewModel.Destination);
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}
