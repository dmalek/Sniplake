using System.Text.Json;
using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class CloseToTrayTests
{
    [Fact]
    public void Defaults_to_keeping_the_app_in_the_tray()
        => Assert.True(new AppSettings().CloseToTray);

    [Fact]
    public void Settings_file_without_the_field_keeps_the_default()
        => Assert.True(JsonSerializer.Deserialize<AppSettings>("{}")!.CloseToTray);

    [Fact]
    public void Turned_off_value_round_trips()
    {
        var json = JsonSerializer.Serialize(new AppSettings { CloseToTray = false });
        Assert.False(JsonSerializer.Deserialize<AppSettings>(json)!.CloseToTray);
    }
}
