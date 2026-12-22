using Avalonia.Controls;
using Sniplake.ViewModels.Folders;

namespace Sniplake.Folders;

/// <summary>
/// The view of <see cref="FolderTreePaneViewModel"/>: two trees (the project the AI is locked to, and the other projects) that share one chosen folder, <see cref="FolderTreePaneViewModel.SelectedNode"/>: choosing in one clears the other.
/// </summary>
public partial class FolderTreePane : UserControl
{
    private bool _syncing;

    public FolderTreePane()
    {
        InitializeComponent();
        FocusTree.SelectionChanged += (_, e) => Chosen(e, FocusTree, MainTree);
        MainTree.SelectionChanged += (_, e) => Chosen(e, MainTree, FocusTree);
        DataContextChanged += (_, _) =>
        {
            if (DataContext is FolderTreePaneViewModel viewModel)
            {
                viewModel.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(FolderTreePaneViewModel.SelectedNode))
                    {
                        Show(viewModel);
                    }
                };
                Show(viewModel);
            }
        };
    }

    /// <summary>A folder was chosen in one of the trees: it is the chosen folder, and the other tree has none.</summary>
    private void Chosen(SelectionChangedEventArgs e, TreeView own, TreeView other)
    {
        if (_syncing || e.AddedItems.Count == 0 || e.AddedItems[0] is not FolderNode node || DataContext is not FolderTreePaneViewModel viewModel)
        {
            return;
        }

        _syncing = true;
        try
        {
            other.SelectedItem = null;
            viewModel.SelectedNode = node;
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>The chosen folder was set by the view model (a refresh, a command): the tree that has it shows it chosen.</summary>
    private void Show(FolderTreePaneViewModel viewModel)
    {
        if (_syncing)
        {
            return;
        }

        _syncing = true;
        try
        {
            var node = viewModel.SelectedNode;
            var inFocus = node is not null && viewModel.FocusRoots.Any(root => Contains(root, node));
            FocusTree.SelectedItem = inFocus ? node : null;
            MainTree.SelectedItem = inFocus ? null : node;
        }
        finally
        {
            _syncing = false;
        }
    }

    private static bool Contains(FolderNode root, FolderNode node) => root == node || root.Children.Any(child => Contains(child, node));
}
