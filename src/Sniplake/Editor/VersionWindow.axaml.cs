using Avalonia.Controls;

namespace Sniplake.Editor;

/// <summary>A saved version of a document, rendered and read only, in a window of its own (opened from the History card).</summary>
public partial class VersionWindow : Window
{
    public VersionWindow()
        : this(string.Empty, string.Empty)
    {
    }

    public VersionWindow(string title, string markdown)
    {
        InitializeComponent();
        Title = title.Length > 0 ? title + " – Sniplake" : "Sniplake";
        Preview.Markdown = markdown;
    }
}
