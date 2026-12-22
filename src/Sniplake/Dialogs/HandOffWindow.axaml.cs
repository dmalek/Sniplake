using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.Dialogs;

namespace Sniplake.Dialogs;

/// <summary>Hand off: why a document went, where, whether it comes back, and optionally an export. Closes with the answer, or null when cancelled.</summary>
public partial class HandOffWindow : Window
{
    public HandOffWindow() => InitializeComponent();

    public HandOffWindow(HandOffViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        Opened += (_, _) => this.FindControl<ComboBox>("ForBox")!.Focus();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private async void Browse_Click(object? sender, RoutedEventArgs e) => await ((HandOffViewModel)DataContext!).BrowseAsync();

    private async void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (await ((HandOffViewModel)DataContext!).BuildAsync() is { } answer)
        {
            Close(answer);
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}
