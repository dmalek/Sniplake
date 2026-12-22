using Sniplake.ViewModels;

namespace Sniplake.ViewModels.Tests;

public class AppDataLocationTests
{
    private static readonly string Home = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "home"));

    [Fact]
    public void Windows_uses_app_data_folder()
    {
        var appData = Path.Combine(Home, "AppData");
        var location = AppDataLocation.For(Platform.Windows, Home, appData);
        Assert.Equal(Path.Combine(appData, "Sniplake", "settings.json"), location.SettingsFilePath);
    }

    [Fact]
    public void MacOs_uses_application_support()
    {
        var location = AppDataLocation.For(Platform.MacOs, Home, Path.Combine(Home, ".config"));
        Assert.Equal(Path.Combine(Home, "Library", "Application Support", "Sniplake", "settings.json"), location.SettingsFilePath);
    }

    [Fact]
    public void Linux_uses_dot_config_without_xdg()
    {
        var location = AppDataLocation.For(Platform.Linux, Home, Path.Combine(Home, ".config"));
        Assert.Equal(Path.Combine(Home, ".config", "sniplake", "settings.json"), location.SettingsFilePath);
    }

    [Fact]
    public void Linux_prefers_absolute_xdg_config_home()
    {
        var xdg = Path.Combine(Home, "xdg");
        var location = AppDataLocation.For(Platform.Linux, Home, Path.Combine(Home, ".config"), xdg);
        Assert.Equal(Path.Combine(xdg, "sniplake", "settings.json"), location.SettingsFilePath);
    }

    [Fact]
    public void Linux_ignores_relative_xdg_config_home()
    {
        var location = AppDataLocation.For(Platform.Linux, Home, Path.Combine(Home, ".config"), "relative/path");
        Assert.Equal(Path.Combine(Home, ".config", "sniplake", "settings.json"), location.SettingsFilePath);
    }
}
