using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Sniplake.Converters;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Editor;

namespace Sniplake.Documents;

/// <summary>The toolbar of the document list, drawn over the list and the editor (see PaneHost). Its DataContext is the list's view model.</summary>
public partial class DocumentListToolbar : UserControl
{
    public DocumentListToolbar() => InitializeComponent();

    /// <summary>
    /// The "+" menu, like the Windows app's: the types of the project (a document of that type is created in the selected folder),
    /// a plain new document when the project has none, and a new folder.
    /// </summary>
    private async void New_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control button || DataContext is not DocumentListPaneViewModel { Commands: { } commands } list)
        {
            return;
        }

        var kinds = await list.NewKindsAsync();

        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (var kind in kinds)
        {
            var chosen = kind.Kind;
            flyout.Items.Add(Item(kind.Label, kind.Icon, kind.Color, () => _ = commands.CreateDocumentAsync(chosen)));
        }

        if (kinds.Count == 0)
        {
            flyout.Items.Add(Item(list.NewLabel, "note", null, () => _ = commands.CreateDocumentAsync()));
        }

        if (list.CanCreateFolder)
        {
            flyout.Items.Add(new Separator());
            flyout.Items.Add(Item(list.NewFolderLabel, "folder-add", null, () => commands.NewFolderCommand.Execute(null)));
        }

        flyout.ShowAt(button);
    }

    private static MenuItem Item(string header, string icon, string? color, Action click)
    {
        var glyph = new TextBlock { Text = IconGlyphConverter.GlyphOf(icon) };
        glyph.Classes.Add("icon");
        if (color is not null && Color.TryParse(color, out var parsed))
        {
            glyph.Foreground = new SolidColorBrush(parsed);
        }

        var item = new MenuItem { Header = header, Icon = glyph };
        item.Click += (_, _) => click();
        return item;
    }
}
