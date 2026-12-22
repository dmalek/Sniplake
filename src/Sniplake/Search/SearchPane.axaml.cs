using Avalonia.Controls;
using Avalonia.Input;
using Sniplake.ViewModels.Search;

namespace Sniplake.Search;

/// <summary>The view of <see cref="SearchPaneViewModel"/>: the criteria on the left, the results on the right (double click or Enter opens one, Ctrl+Enter opens it in a window of its own).</summary>
public partial class SearchPane : UserControl
{
    public SearchPane()
    {
        InitializeComponent();
        ResultList.DoubleTapped += (_, _) => (DataContext as SearchPaneViewModel)?.OpenSelected();
        ResultList.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                if (e.KeyModifiers == KeyModifiers.Control)
                {
                    (DataContext as SearchPaneViewModel)?.OpenSelectedInWindow();
                }
                else
                {
                    (DataContext as SearchPaneViewModel)?.OpenSelected();
                }

                e.Handled = true;
            }
        };
    }
}
