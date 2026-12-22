using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.Dialogs;

namespace Sniplake.Dialogs;

/// <summary>Export: asks for the format and the folder a document is written to. Closes with the chosen target, or null when cancelled.</summary>
public partial class ExportWindow : Window
{
    public ExportWindow() => InitializeComponent();

    public ExportWindow(ExportViewModel viewModel)
        : this() => DataContext = viewModel;

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private async void Browse_Click(object? sender, RoutedEventArgs e) => await ((ExportViewModel)DataContext!).BrowseAsync();

    private async void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (await ((ExportViewModel)DataContext!).BuildAsync() is { } target)
        {
            Close(target);
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}
