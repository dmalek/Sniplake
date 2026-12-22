using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class SettingsServiceTests
{
    [Fact]
    public async Task Load_MissingFile_ReturnsDefaults()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(Path.Combine(temp.Path, "settings.json"));

        var settings = await service.LoadAsync();

        Assert.Null(settings.RootFolder);
        Assert.Equal(30, settings.RecycleBinDays);
    }

    [Fact]
    public async Task SaveThenLoad_RoundTrips()
    {
        using var temp = new TempDirectory();
        var service = new SettingsService(Path.Combine(temp.Path, "sub", "settings.json"));

        await service.SaveAsync(new AppSettings
        {
            Workspaces = [new Workspace("Default", @"C:\Data")],
            ActiveWorkspace = "Default",
            RecycleBinDays = 50,
        });
        var loaded = await service.LoadAsync();

        Assert.Equal(@"C:\Data", loaded.RootFolder);
        Assert.Equal(50, loaded.RecycleBinDays);
    }

    [Fact]
    public async Task Load_CorruptFile_ReturnsDefaultsAndKeepsBackup()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        await File.WriteAllTextAsync(path, "{ not json");

        var settings = await new SettingsService(path).LoadAsync();

        Assert.Null(settings.RootFolder);
        Assert.True(File.Exists(path + ".bad"));
    }
}
