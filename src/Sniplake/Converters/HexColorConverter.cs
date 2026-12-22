using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Sniplake.Converters;

/// <summary>#RRGGBB to a brush; with the parameter "tile" the brush is faint (the background behind an icon).</summary>
public sealed class HexColorConverter : IValueConverter
{
    public static readonly HexColorConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string hex || !Color.TryParse(hex, out var color))
        {
            return null;
        }

        return new SolidColorBrush(parameter as string == "tile" ? Color.FromArgb(0x1A, color.R, color.G, color.B) : color);
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
