using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.Projects;

namespace Sniplake.Dialogs;

/// <summary>
/// The properties of a document kind in a project (description, icon and colour). Closes with what was chosen, or null when
/// cancelled; nothing is saved here.
/// </summary>
public partial class KindPropertiesWindow : Window
{
    public KindPropertiesWindow() => InitializeComponent();

    public KindPropertiesWindow(KindPropertiesViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private KindPropertiesViewModel ViewModel => (KindPropertiesViewModel)DataContext!;

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel.CanAccept)
        {
            Close(ViewModel.Build());
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}
