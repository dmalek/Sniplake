using Avalonia;
using Avalonia.Styling;
using Sniplake.Core.Settings;

namespace Sniplake.Dialogs;

/// <summary>Sets the theme of the application from the setting (System follows the operating system).</summary>
public static class ThemeApplier
{
    public static void Apply(AppTheme theme)
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = theme switch
            {
                AppTheme.Light => ThemeVariant.Light,
                AppTheme.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
        }
    }
}
