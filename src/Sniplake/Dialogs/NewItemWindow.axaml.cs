using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.Documents;

namespace Sniplake.Dialogs;

/// <summary>A new document: title, template and text. Closes with the answer, or null when cancelled; nothing is saved here.</summary>
public partial class NewItemWindow : Window
{
    public NewItemWindow() => InitializeComponent();

    public NewItemWindow(NewItemViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        Opened += (_, _) => this.FindControl<TextBox>("TitleBox")?.Focus();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void Ok_Click(object? sender, RoutedEventArgs e) => Close(((NewItemViewModel)DataContext!).Build());

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}
