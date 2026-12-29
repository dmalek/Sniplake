using Avalonia.Controls;
using Avalonia.Interactivity;
using Sniplake.ViewModels.ActionsPage;

namespace Sniplake.ActionsPage;

/// <summary>The view of <c>ActionsPaneViewModel</c>: the list of actions on the left, the text of the chosen one on the right.</summary>
public partial class ActionsPane : UserControl
{
    public ActionsPane()
    {
        InitializeComponent();
        // Ctrl+S, Ctrl+E and F5 of the editor also work while the focus is on the buttons above it.
        KeyDown += (_, e) => Surface.HandleKey(e);
    }

    /// <summary>
    /// The menu of built-in actions is built when the button is pressed, so it lists exactly those missing from the actions folder
    /// at that moment, and is complete before it is shown (so it is placed right under the button).
    /// </summary>
    private async void OnDefaultsClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || DataContext is not ActionsPaneViewModel viewModel)
        {
            return;
        }

        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        var missing = await viewModel.MissingDefaultsAsync();
        if (missing.Count == 0)
        {
            flyout.Items.Add(new MenuItem { Header = viewModel.AddDefaultNoneLabel, IsEnabled = false });
        }

        foreach (var action in missing)
        {
            var item = new MenuItem { Header = action.Title };
            var chosen = action;
            item.Click += async (_, _) => await viewModel.AddDefaultAsync(chosen);
            flyout.Items.Add(item);
        }

        flyout.ShowAt(button);
    }
}
