using System.Text.Json;
using Sniplake.Core.Settings;

namespace Sniplake.Core.Tests;

public class McpSettingsTests
{
    [Fact]
    public async Task Settings_saved_before_mcp_existed_still_load_with_the_defaults()
    {
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "settings.json");
        await File.WriteAllTextAsync(path, """{ "Language": "hr", "MaxHistoryItems": 50 }""");

        var settings = await new SettingsService(path).LoadAsync();

        Assert.Equal("hr", settings.Language);
    }

    [Fact]
    public async Task A_saved_tag_setting_from_an_earlier_version_is_ignored()
    {
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "settings.json");
        await File.WriteAllTextAsync(path, """{ "Language": "hr", "McpDocumentTag": "Assistant" }""");

        var settings = await new SettingsService(path).LoadAsync();

        Assert.Equal("hr", settings.Language);
        Assert.Equal("AI", McpSettingsRules.DocumentTag);
    }

    [Theory]
    [InlineData("mcp", true)]
    [InlineData("izvještaji", true)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    [InlineData("a,b", false)]
    [InlineData("a\nb", false)]
    public void A_tag_needs_text_without_commas_or_line_breaks(string? input, bool valid) =>
        Assert.Equal(valid, McpSettingsRules.IsValidTag(input));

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
    public void Codex_config_is_a_toml_table_with_a_literal_command_string()
    {
        var text = McpClientConfig.Build(McpClient.Codex, @"D:\x\sniplake-mcp.exe");

        Assert.Equal("[mcp_servers.sniplake]" + Environment.NewLine + @"command = 'D:\x\sniplake-mcp.exe'", text);
    }

    [Fact]
    public void Codex_config_escapes_a_path_with_an_apostrophe()
    {
        var text = McpClientConfig.Build(McpClient.Codex, @"C:\Sniplake's\sniplake-mcp.exe");

        Assert.EndsWith("command = \"C:\\\\Sniplake's\\\\sniplake-mcp.exe\"", text);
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
    [InlineData(McpClient.Codex, ".codex/config.toml")]
    public void Each_client_has_its_target_file(McpClient client, string file) =>
        Assert.Equal(file, McpClientConfig.TargetFile(client));
}
