using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Sniplake.Core.Localization;

namespace Sniplake.Dialogs;

/// <summary>
/// The text of one block of a document (Markdown) in a box of its own. Closes with the text, or null when cancelled
/// (Escape or Cancel); Ctrl+Enter accepts. Nothing is saved here.
/// </summary>
public sealed class BlockEditWindow : Window
{
    private readonly TextBox _box;

    public BlockEditWindow(string title, string text)
    {
        Title = title;
        Width = 620;
        Height = 380;
        MinWidth = 420;
        MinHeight = 240;
        CanMinimize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _box = new TextBox
        {
            Text = text,
            AcceptsReturn = true,
            AcceptsTab = false,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace"),
            FontSize = 14,
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        _box.AttachedToVisualTree += (_, _) =>
        {
            _box.Focus();
            _box.CaretIndex = _box.Text?.Length ?? 0; // typing continues after the template (a marker, a fence...)
        };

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

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                Close(_box.Text ?? string.Empty);
                e.Handled = true;
            }
        };
    }
}
