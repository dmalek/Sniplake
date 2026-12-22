using System.Text.Json;
using ModelContextProtocol.Protocol;
using Sniplake.Core.Settings;

namespace Sniplake.Mcp;

/// <summary>Turns a tool call into a record for the user's log: what was asked, never document text.</summary>
public static class McpRequestRecorder
{
    private const int MaxValueChars = 120;
    private const int MaxMessageChars = 300;

    // Arguments that carry document text or values for it: only their length is recorded.
    private static readonly HashSet<string> TextArguments = new(StringComparer.OrdinalIgnoreCase) { "content", "append", "values" };

    public static string DescribeArguments(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || arguments.Count == 0)
        {
            return string.Empty;
        }

        return string.Join("; ", arguments.Select(a => $"{a.Key}={DescribeValue(a.Key, a.Value)}"));
    }

    public static string DescribeClient(Implementation? client) =>
        client is null || string.IsNullOrWhiteSpace(client.Name)
            ? string.Empty
            : Clean(string.IsNullOrWhiteSpace(client.Version) ? client.Name : $"{client.Name} {client.Version}", 80);

    public static McpRequestEntry Create(string tool, string workspace, IDictionary<string, JsonElement>? arguments, CallToolResult? result, Exception? error, Implementation? client = null)
    {
        // McpException messages are written for the assistant and never contain paths or document text; other exceptions may.
        var message = error is not null
            ? error is ModelContextProtocol.McpException ? error.Message : "The request failed."
            : result?.IsError == true
                ? result.Content.OfType<TextContentBlock>().Select(t => t.Text).FirstOrDefault() ?? string.Empty
                : string.Empty;

        string? Argument(string name) =>
            arguments is not null && arguments.TryGetValue(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        return new McpRequestEntry(
            DateTimeOffset.Now, Clean(tool, 80), Clean(workspace, 80), Clean(DescribeArguments(arguments), 600),
            Success: error is null && result?.IsError != true, Message: Clean(message, MaxMessageChars), Client: DescribeClient(client),
            Action: Clean(McpActionDescription.ActionFor(tool), 80),
            Subject: Clean(McpActionDescription.SubjectFor(tool, Argument), MaxValueChars));
    }

    private static string DescribeValue(string name, JsonElement value)
    {
        if (TextArguments.Contains(name))
        {
            var length = value.ValueKind == JsonValueKind.String ? value.GetString()!.Length : value.GetRawText().Length;
            return $"({length} chars)";
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        return Clean(text, MaxValueChars);
    }

    private static string Clean(string text, int max)
    {
        var clean = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        return clean.Length <= max ? clean : clean[..max] + "…";
    }
}
