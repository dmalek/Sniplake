using Avalonia;
using Avalonia.Controls;
using Sniplake.Converters;

namespace Sniplake.Controls;

/// <summary>
/// <c>mi:MenuIcon.Name="rename"</c> on a <see cref="MenuItem"/> gives it the icon of that name (the same names and glyphs as the
/// navigation and the rail, see <see cref="IconGlyphConverter"/>), drawn in the icon font like everywhere else.
/// </summary>
public static class MenuIcon
{
    public static readonly AttachedProperty<string?> NameProperty =
        AvaloniaProperty.RegisterAttached<MenuItem, MenuItem, string?>("Name");

    static MenuIcon() => NameProperty.Changed.AddClassHandler<MenuItem>((item, e) =>
    {
        if (e.NewValue is not string name)
        {
            item.Icon = null;
            return;
        }

        var glyph = new TextBlock { Text = IconGlyphConverter.GlyphOf(name), FontSize = 14 };
        glyph.Classes.Add("icon");
        item.Icon = glyph;
    });

    public static string? GetName(MenuItem item) => item.GetValue(NameProperty);

    public static void SetName(MenuItem item, string? value) => item.SetValue(NameProperty, value);
}
