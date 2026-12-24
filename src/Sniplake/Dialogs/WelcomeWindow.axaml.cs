using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.Onboarding;

namespace Sniplake.Dialogs;

/// <summary>The welcome dialog of the first run. It is shown before the main window; <see cref="WelcomeViewModel.Finished"/> says whether the person went through it or skipped it.</summary>
public partial class WelcomeWindow : Window
{
    public WelcomeWindow() => InitializeComponent();

    public WelcomeWindow(WelcomeViewModel viewModel)
        : this() => DataContext = viewModel;

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private WelcomeViewModel Model => (WelcomeViewModel)DataContext!;

    private async void Next_Click(object? sender, RoutedEventArgs e)
    {
        if (await Model.NextAsync())
        {
            Close();
        }
    }

    private void Skip_Click(object? sender, RoutedEventArgs e) => Close();

    private async void Copy_Click(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is not { } clipboard)
        {
            return;
        }

        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(Model.ConfigText));
        await clipboard.SetDataAsync(data);
    }
}
