using Avalonia.Controls;
using Sniplake.Converters;

namespace Sniplake.Editor;

/// <summary>One icon tile of an <see cref="IconQuickBar"/>: the icon, its name (shown under the tiles), what it does and whether it can be used. <c>Highlight</c> draws it in the colours of a note to the AI.</summary>
public sealed record QuickTile(string IconName, string Label, Action Choose, bool Enabled = true, bool Highlight = false);

/// <summary>
/// A row of icon tiles in a menu, like the status badges of the context menu of a document (wrapped after six). The name of the tile under
/// the pointer is shown under them, or else <paramref name="heading"/>. One click does what the tile says.
/// </summary>
public partial class IconQuickBar : UserControl
{
    private const int TilesPerRow = 6;
    private const double TileWidth = 40; // 34 and the margins

    public IconQuickBar(IReadOnlyList<QuickTile> tiles, string heading)
    {
        InitializeComponent();
        // A little room more than the tiles need, so that rounding never pushes the last tile into a row of its own.
        Tiles.Width = Math.Min(tiles.Count, TilesPerRow) * TileWidth + 6;
        foreach (var tile in tiles)
        {
            var icon = new TextBlock { FontSize = 16, Text = IconGlyphConverter.GlyphOf(tile.IconName) };
            icon.Classes.Add("icon");
            var button = new Button { Content = icon, IsEnabled = tile.Enabled };
            button.Classes.Add("kind");
            if (tile.Highlight)
            {
                button.Classes.Add("note");
            }

            Avalonia.Automation.AutomationProperties.SetName(button, tile.Label);
            button.PointerEntered += (_, _) => Caption.Text = tile.Label;
            button.PointerExited += (_, _) => Caption.Text = heading;
            button.Click += (_, _) => tile.Choose();
            Tiles.Children.Add(button);
        }

        Caption.Text = heading;
    }
}
