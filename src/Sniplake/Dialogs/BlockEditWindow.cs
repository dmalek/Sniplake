using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Sniplake.Core.Localization;
using Sniplake.Core.Markdown;

namespace Sniplake.Dialogs;

/// <summary>
/// The text of one block of a document (Markdown) in a box of its own. Closes with the text, or null when cancelled
/// (Escape or Cancel); Ctrl+Enter accepts. Nothing is saved here. The box fits the text (see <see cref="BlockEditShape"/>): a
/// heading is one line and Enter accepts, a list item is a low wide box where Enter starts the next item (Enter on an empty
/// item accepts), a table is as wide and tall as its rows.
/// </summary>
public sealed class BlockEditWindow : Window
{
    private readonly TextBox _box;

    public BlockEditWindow(string title, string text)
    {
        Title = title;
        var shape = BlockEditShapes.Of(text);
        (Width, Height) = SizeFor(shape, text);
        MinWidth = 420;
        MinHeight = shape == BlockEditShape.SingleLine ? 150 : 200;
        CanMinimize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _box = new TextBox
        {
            Text = text,
            AcceptsReturn = shape != BlockEditShape.SingleLine,
            AcceptsTab = false,
            TextWrapping = shape is BlockEditShape.Table or BlockEditShape.SingleLine ? TextWrapping.NoWrap : TextWrapping.Wrap,
            FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace"),
            FontSize = 14,
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        // Focusing on attach is too early: the window is not active yet (and a closing menu hands focus back to the page), so the
        // focus is set once the window is open and again when it becomes active, only until the box really has it.
        var focused = false;
        void FocusBox()
        {
            if (focused)
            {
                return;
            }

            focused = _box.Focus();
            _box.CaretIndex = _box.Text?.Length ?? 0; // typing continues after the template (a marker, a fence...)
        }

        Opened += (_, _) => Dispatcher.UIThread.Post(FocusBox, DispatcherPriority.Input);
        Activated += (_, _) => Dispatcher.UIThread.Post(FocusBox, DispatcherPriority.Input);

        var ok = new Button { Content = Loc.T("common.ok"), IsDefault = false, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => Close(_box.Text ?? string.Empty);
        var cancel = new Button { Content = Loc.T("common.cancel"), IsCancel = true, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel.Click += (_, _) => Close(null);
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { ok, cancel },
        };

        var layout = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
        buttons.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(buttons, Dock.Bottom);
        layout.Children.Add(buttons);
        layout.Children.Add(_box);
        Content = layout;

        // Tunnelling: the box would otherwise handle Enter itself before the window sees it.
        _box.AddHandler(KeyDownEvent, (_, e) => OnBoxKeyDown(shape, e), Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private static (double Width, double Height) SizeFor(BlockEditShape shape, string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var longest = lines.Max(l => l.Length);
        const double chrome = 150; // title bar, margins, buttons, padding of the box
        return shape switch
        {
            BlockEditShape.SingleLine => (720, 170),
            BlockEditShape.ListItem => (720, 230),
            BlockEditShape.Table => (Math.Clamp(longest * 8.6 + 80, 620, 1200), Math.Clamp(lines.Length * 22 + chrome + 40, 300, 700)),
            _ => (620, Math.Clamp(lines.Length * 22 + chrome + 100, 380, 640)),
        };
    }

    private void OnBoxKeyDown(BlockEditShape shape, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) || shape == BlockEditShape.SingleLine)
        {
            Close(_box.Text ?? string.Empty);
            e.Handled = true;
            return;
        }

        if (shape is not (BlockEditShape.ListItem or BlockEditShape.Table) || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            return; // Shift+Enter is a plain line break
        }

        var value = _box.Text ?? string.Empty;
        if (shape == BlockEditShape.Table)
        {
            e.Handled = AddTableRow(value);
            return;
        }

        var caret = Math.Min(_box.CaretIndex, value.Length);
        var lineStart = value[..caret].LastIndexOf('\n') + 1;
        if (BlockEditShapes.NextItemPrefix(value[lineStart..caret]) is not { } prefix)
        {
            return;
        }

        e.Handled = true;
        if (prefix.Length == 0)
        {
            // Enter on an item with no text: the list ends here, and the empty marker is dropped.
            Close((value[..lineStart] + value[caret..]).Trim());
            return;
        }

        var insert = "\n" + prefix;
        _box.Text = value[..caret] + insert + value[caret..];
        _box.CaretIndex = caret + insert.Length;
    }

    // A new empty row under the row the caret is in, with the same number of cells; typing starts in its first cell.
    private bool AddTableRow(string value)
    {
        var caret = Math.Min(_box.CaretIndex, value.Length);
        var lineStart = value[..caret].LastIndexOf('\n') + 1;
        var lineEnd = value.IndexOf('\n', caret);
        if (lineEnd < 0)
        {
            lineEnd = value.Length;
        }

        if (BlockEditShapes.NextTableRow(value[lineStart..lineEnd].TrimEnd('\r')) is not { } row)
        {
            return false;
        }

        _box.Text = value[..lineEnd] + "\n" + row + value[lineEnd..];
        _box.CaretIndex = lineEnd + 1 + BlockEditShapes.TableRowCaret;
        return true;
    }
}
