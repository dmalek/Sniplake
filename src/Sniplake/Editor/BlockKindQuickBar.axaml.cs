using Avalonia.Controls;
using Sniplake.Converters;
using Sniplake.Core.Localization;
using Sniplake.Core.Markdown;

namespace Sniplake.Editor;

/// <summary>
/// The icon tiles of the "+" menu, one for each kind of block in <paramref name="kinds"/> (the note to the AI is yellow). The name of the
/// kind under the pointer is shown under them, or else the heading of the menu.
/// </summary>
public partial class BlockKindQuickBar : UserControl
{
    private readonly string _heading = Loc.T("blockEdit.add");

    public BlockKindQuickBar(IEnumerable<MarkdownBlockKind> kinds, Action<MarkdownBlockKind> chosen)
    {
        InitializeComponent();
        foreach (var kind in kinds)
        {
            var picked = kind;
            var label = Loc.T(MarkdownBlockTemplates.LabelKey(kind));
            var icon = new TextBlock { FontSize = 16, Text = IconGlyphConverter.GlyphOf(MarkdownBlockTemplates.IconName(kind)) };
            icon.Classes.Add("icon");
            var button = new Button { Content = icon };
            button.Classes.Add("kind");
            if (kind == MarkdownBlockKind.NoteToAi)
            {
                button.Classes.Add("note");
            }

            Avalonia.Automation.AutomationProperties.SetName(button, label);
            button.PointerEntered += (_, _) => Caption.Text = label;
            button.PointerExited += (_, _) => Caption.Text = _heading;
            button.Click += (_, _) => chosen(picked);
            Tiles.Children.Add(button);
        }

        Caption.Text = _heading;
    }
}
