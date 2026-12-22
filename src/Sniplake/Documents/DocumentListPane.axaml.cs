using Avalonia.Controls;
using Sniplake.Controls;
using Sniplake.Core.Actions;
using Sniplake.ViewModels.Actions;
using Avalonia.VisualTree;
using Sniplake.ViewModels.Documents;

namespace Sniplake.Documents;

/// <summary>The view of <see cref="DocumentListPaneViewModel"/>. A double click opens the document in a window of its own.</summary>
public partial class DocumentListPane : UserControl
{
    public DocumentListPane()
    {
        InitializeComponent();
        // A group header is a row of the list, but not a document: it cannot be chosen, focused or clicked.
        List.ContainerPrepared += (_, e) =>
        {
            var isHeader = e.Container.DataContext is DocumentGroupHeader;
            e.Container.Focusable = !isHeader;
            e.Container.IsHitTestVisible = !isHeader;
        };
        List.SelectionChanged += (_, _) =>
        {
            if (DataContext is DocumentListPaneViewModel vm)
            {
                vm.SetSelectedItems(List.SelectedItems!.OfType<DocumentItem>());
            }
        };
        List.ContextMenu!.Opening += (_, _) => _ = FillActionsMenuAsync();
        List.DoubleTapped += (_, e) =>
        {
            // Only a double click on a row (not on the empty part of the list or its scroll bar).
            if (e.Source is Avalonia.Visual visual && visual.FindAncestorOfType<ListBoxItem>() is { DataContext: DocumentItem }
                && DataContext is DocumentListPaneViewModel { Commands: { } commands })
            {
                commands.OpenInWindowCommand.Execute(null);
            }
        };
    }

    /// <summary>
    /// The Actions entry follows the folders of the actions folder in submenus. It is read when the menu opens, so a new action
    /// appears without a restart; until then (and when there is none, or MCP is off) the entry is disabled with the reason as tip.
    /// </summary>
    private async Task FillActionsMenuAsync()
    {
        ActionsItem.IsEnabled = false;
        ActionsItem.Items.Clear();
        ToolTip.SetTip(ActionsItem, null);
        if (DataContext is not DocumentListPaneViewModel { Commands.Actions: { } actions })
        {
            return;
        }

        var menu = await actions.LoadAsync();
        ToolTip.SetTip(ActionsItem, menu.Reason);
        if (menu.Catalog is null)
        {
            return;
        }

        AddItems(ActionsItem, menu.Catalog, actions);
        ActionsItem.IsEnabled = true;
    }

    private static void AddItems(MenuItem parent, ActionFolder folder, DocumentActions actions)
    {
        foreach (var child in folder.Folders)
        {
            var submenu = new MenuItem { Header = child.Name };
            MenuIcon.SetName(submenu, "folder");
            AddItems(submenu, child, actions);
            parent.Items.Add(submenu);
        }

        foreach (var action in folder.Actions)
        {
            var item = new MenuItem { Header = action.Title };
            MenuIcon.SetName(item, "sparkle");
            var chosen = action;
            item.Click += (_, _) => _ = actions.RunAsync(chosen);
            parent.Items.Add(item);
        }
    }
}
