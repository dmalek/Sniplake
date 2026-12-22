using Avalonia.Controls;

namespace Sniplake.Templates;

/// <summary>The view of <c>TemplatesPaneViewModel</c>: the list of templates on the left, the text of the chosen one on the right.</summary>
public partial class TemplatesPane : UserControl
{
    public TemplatesPane()
    {
        InitializeComponent();
        // Ctrl+S, Ctrl+E and F5 of the editor also work while the focus is on the buttons above it.
        KeyDown += (_, e) => Surface.HandleKey(e);
    }
}
