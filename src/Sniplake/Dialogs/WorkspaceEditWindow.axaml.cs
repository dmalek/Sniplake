using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.Workspaces;

namespace Sniplake.Dialogs;

/// <summary>Edits a workspace (new, opened or existing). Closes with what was entered, or null when cancelled.</summary>
public partial class WorkspaceEditWindow : Window
{
    public WorkspaceEditWindow() => InitializeComponent();

    public WorkspaceEditWindow(WorkspaceEditViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        Opened += async (_, _) =>
        {
            if (viewModel.Mode == WorkspaceEditMode.OpenExisting)
            {
                await viewModel.BrowseAsync(); // the folder is the first thing to choose
            }

            this.FindControl<TextBox>("NameBox")!.Focus();
        };
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        if (((WorkspaceEditViewModel)DataContext!).TryBuild() is { } result)
        {
            Close(result);
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}
