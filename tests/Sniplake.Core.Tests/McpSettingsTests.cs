using System.Text.Json;
using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class McpSettingsTests
{
    [Fact]
    public void New_settings_have_the_default_tag()
    {
        var settings = new AppSettings();

        Assert.Equal("AI", settings.McpDocumentTag);
    }

    [Fact]
    public async Task Settings_saved_before_mcp_existed_still_load_with_the_defaults()
    {
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "settings.json");
        await File.WriteAllTextAsync(path, """{ "Language": "hr", "MaxHistoryItems": 50 }""");

        var settings = await new SettingsService(path).LoadAsync();

        Assert.Equal("hr", settings.Language);
        Assert.Equal("AI", settings.McpDocumentTag);
    }

    [Fact]
    public async Task The_mcp_tag_survives_saving_and_loading()
    {
        using var directory = new TempDirectory();
        var service = new SettingsService(Path.Combine(directory.Path, "settings.json"));

        await service.SaveAsync(new AppSettings { McpDocumentTag = "ai" });
        var loaded = await service.LoadAsync();

        Assert.Equal("ai", loaded.McpDocumentTag);
    }

    [Theory]
    [InlineData("mcp", "mcp")]
    [InlineData("  ai  ", "ai")]
    [InlineData("izvještaji", "izvještaji")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    [InlineData("a,b", null)]
    [InlineData("a\nb", null)]
    public void Tag_is_trimmed_and_unusable_tags_give_null(string? input, string? expected) =>
        Assert.Equal(expected, McpSettingsRules.NormalizeTag(input));

    [Theory]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData("a,b", true)]
    [InlineData("a\tb", true)]
    [InlineData("mcp", false)]
    public void A_rejected_tag_is_text_that_cannot_be_used_rather_than_empty_text(string input, bool rejected) =>
        Assert.Equal(rejected, McpSettingsRules.IsRejectedTag(input));

    [Fact]
    public void Writing_stays_on_with_a_usable_tag()
    {
        var result = McpSettingsRules.Enforce(allowCreate: true, allowEdit: true, tag: "mcp");

        Assert.True(result.AllowCreate);
        Assert.True(result.AllowEdit);
        Assert.False(result.SwitchedOff);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Writing_goes_off_without_a_usable_tag(bool create, bool edit)
    {
        foreach (var tag in new[] { "", "  ", null, "a,b" })
        {
            var result = McpSettingsRules.Enforce(create, edit, tag);

            Assert.False(result.AllowCreate);
            Assert.False(result.AllowEdit);
            Assert.True(result.SwitchedOff);
        }
    }

    [Fact]
    public void Nothing_is_reported_as_switched_off_when_both_were_already_off()
    {
        var result = McpSettingsRules.Enforce(false, false, "");

        Assert.False(result.AllowCreate);
        Assert.False(result.AllowEdit);
        Assert.False(result.SwitchedOff);
    }

    [Fact]
    public void Claude_Desktop_config_uses_mcpServers_without_a_type()
    {
        var json = JsonDocument.Parse(McpClientConfig.Build(McpClient.ClaudeDesktop, @"C:\Program Files\Sniplake\mcp\sniplake-mcp.exe"));

        var server = json.RootElement.GetProperty("mcpServers").GetProperty("sniplake");
        Assert.Equal(@"C:\Program Files\Sniplake\mcp\sniplake-mcp.exe", server.GetProperty("command").GetString());
        Assert.False(server.TryGetProperty("type", out _));
        Assert.Equal(0, server.GetProperty("args").GetArrayLength());
    }

    [Fact]
    public void Claude_Code_config_uses_mcpServers_with_a_stdio_type()
    {
        var json = JsonDocument.Parse(McpClientConfig.Build(McpClient.ClaudeCode, @"D:\x\sniplake-mcp.exe"));

        var server = json.RootElement.GetProperty("mcpServers").GetProperty("sniplake");
        Assert.Equal("stdio", server.GetProperty("type").GetString());
        Assert.Equal(@"D:\x\sniplake-mcp.exe", server.GetProperty("command").GetString());
    }

    [Fact]
    public void VS_Code_config_uses_servers_with_a_stdio_type()
    {
        var json = JsonDocument.Parse(McpClientConfig.Build(McpClient.VsCode, @"D:\x\sniplake-mcp.exe"));

        Assert.False(json.RootElement.TryGetProperty("mcpServers", out _));
        var server = json.RootElement.GetProperty("servers").GetProperty("sniplake");
        Assert.Equal("stdio", server.GetProperty("type").GetString());
        Assert.Equal(@"D:\x\sniplake-mcp.exe", server.GetProperty("command").GetString());
    }

    [Fact]
    public void Paths_with_special_characters_are_escaped_and_stay_readable()
    {
        var path = @"C:\Korisnici\Đuro Šimić\Sniplake's\sniplake-mcp.exe";
        var text = McpClientConfig.Build(McpClient.ClaudeCode, path);

        Assert.Contains("Đuro Šimić", text);
        Assert.Equal(path, JsonDocument.Parse(text).RootElement.GetProperty("mcpServers").GetProperty("sniplake").GetProperty("command").GetString());
    }

    [Theory]
    [InlineData(McpClient.ClaudeDesktop, "claude_desktop_config.json")]
    [InlineData(McpClient.ClaudeCode, ".mcp.json")]
    [InlineData(McpClient.VsCode, ".vscode/mcp.json")]
    public void Each_client_has_its_target_file(McpClient client, string file) =>
        Assert.Equal(file, McpClientConfig.TargetFile(client));
}
