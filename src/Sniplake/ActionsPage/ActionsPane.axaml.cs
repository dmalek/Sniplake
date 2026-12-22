using Avalonia.Controls;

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
}
