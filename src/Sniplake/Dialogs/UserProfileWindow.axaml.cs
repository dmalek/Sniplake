using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.Dialogs;

namespace Sniplake.Dialogs;

/// <summary>Edits the user profile (name and email). Closes with the profile entered, or null when cancelled.</summary>
public partial class UserProfileWindow : Window
{
    public UserProfileWindow() => InitializeComponent();

    public UserProfileWindow(UserProfileViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        Opened += (_, _) =>
        {
            var box = this.FindControl<TextBox>("NameBox")!;
            box.Focus();
            box.SelectAll();
        };
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (((UserProfileViewModel)DataContext!).TryBuild() is { } profile)
        {
            Close(profile);
        }
        else
        {
            this.FindControl<TextBox>("EmailBox")!.Focus();
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}
