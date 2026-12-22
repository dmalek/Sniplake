using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using Sniplake.ViewModels.Workspaces;

namespace Sniplake.Dialogs;

/// <summary>The list of workspaces. It closes itself when another workspace has been loaded.</summary>
public partial class WorkspacesWindow : Window
{
    public WorkspacesWindow() => InitializeComponent();

    public WorkspacesWindow(WorkspacesViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        viewModel.CloseRequested += (_, _) => Close();
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private WorkspacesViewModel ViewModel => (WorkspacesViewModel)DataContext!;

    private void WorkspaceList_DoubleTapped(object? sender, TappedEventArgs e)
    {
        // A double click on a workspace switches to it.
        if (e.Source is Avalonia.Visual visual && visual.FindAncestorOfType<ListBoxItem>() is not null && ViewModel.SwitchCommand.CanExecute(null))
        {
            ViewModel.SwitchCommand.Execute(null);
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
