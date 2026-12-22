using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sniplake.Core.Settings;

public enum McpClient
{
    ClaudeDesktop,
    ClaudeCode,
    VsCode,
}

/// <summary>The text that connects an MCP client to <c>sniplake-mcp.exe</c>; each client has its own format.</summary>
public static class McpClientConfig
{
    public const string ServerName = "sniplake";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Build(McpClient client, string executablePath)
    {
        var server = new JsonObject();
        if (client != McpClient.ClaudeDesktop)
        {
            server["type"] = "stdio";
        }
        server["command"] = executablePath;
        server["args"] = new JsonArray();

        var root = new JsonObject
        {
            // VS Code calls the list "servers"; Claude Desktop and Claude Code call it "mcpServers".
            [client == McpClient.VsCode ? "servers" : "mcpServers"] = new JsonObject { [ServerName] = server },
        };
        return root.ToJsonString(JsonOptions);
    }

    /// <summary>The file the text belongs in, relative to what the client uses (shown to the user).</summary>
    public static string TargetFile(McpClient client) => client switch
    {
        McpClient.ClaudeDesktop => "claude_desktop_config.json",
        McpClient.ClaudeCode => ".mcp.json",
        McpClient.VsCode => ".vscode/mcp.json",
        _ => throw new ArgumentOutOfRangeException(nameof(client)),
    };
}
