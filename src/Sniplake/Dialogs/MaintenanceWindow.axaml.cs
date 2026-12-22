using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.Projects;

namespace Sniplake.Dialogs;

/// <summary>The maintenance dialog of a project. Closes with true when the person pressed Clean up (the ticks are read from the view model), otherwise false.</summary>
public partial class MaintenanceWindow : Window
{
    public MaintenanceWindow() => InitializeComponent();

    public MaintenanceWindow(MaintenanceViewModel viewModel)
        : this() => DataContext = viewModel;

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void Run_Click(object? sender, RoutedEventArgs e) => Close(true);

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
