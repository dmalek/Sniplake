using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Sniplake.Converters;

/// <summary>The fixed colours of the AI activity card (green, red, amber, grey), as in the Windows app: they read in both themes.</summary>
public static class AiBrushes
{
    private static readonly IBrush Green = new SolidColorBrush(Color.FromRgb(0x1F, 0x9D, 0x55));
    private static readonly IBrush Red = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D));
    private static readonly IBrush Amber = new SolidColorBrush(Color.FromRgb(0xC9, 0x8A, 0x00));
    private static readonly IBrush Grey = new SolidColorBrush(Color.FromRgb(0x8F, 0x8F, 0x8F));

    /// <summary>Active assistant: green dot, an idle one grey.</summary>
    public static IValueConverter Dot { get; } = new BoolBrush(Green, Grey);

    /// <summary>Allowed: green mark, never: red.</summary>
    public static IValueConverter Mark { get; } = new BoolBrush(Green, Red);

    /// <summary>A failed request is amber, an answered one grey.</summary>
    public static IValueConverter Result { get; } = new BoolBrush(Amber, Grey);

    private sealed class BoolBrush(IBrush whenTrue, IBrush whenFalse) : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is true ? whenTrue : whenFalse;

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
