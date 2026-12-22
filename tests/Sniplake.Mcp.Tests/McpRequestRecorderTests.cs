using System.Text.Json;
using Sniplake.Mcp;

namespace Sniplake.Mcp.Tests;

public class McpRequestRecorderTests
{
    private static IDictionary<string, JsonElement> Args(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    [Fact]
    public void Document_text_is_recorded_only_as_a_length()
    {
        var text = McpRequestRecorder.DescribeArguments(Args("""{"title":"Upit","content":"vrlo-posebna-recenica","append":"jos-nesto"}"""));

        Assert.Contains("title=Upit", text);
        Assert.Contains("content=(21 chars)", text);
        Assert.DoesNotContain("vrlo-posebna-recenica", text);
        Assert.DoesNotContain("jos-nesto", text);
    }

    [Fact]
    public void Long_values_are_cut_and_line_breaks_removed()
    {
        var text = McpRequestRecorder.DescribeArguments(Args($$"""{"query":"{{new string('x', 500)}}\nrest"}"""));

        Assert.True(text.Length < 200);
        Assert.DoesNotContain('\n', text);
    }

    [Fact]
    public void Client_is_recorded_with_its_version_and_empty_when_unknown()
    {
        var client = new ModelContextProtocol.Protocol.Implementation { Name = "claude-code", Version = "2.1" };

        Assert.Equal("claude-code 2.1", McpRequestRecorder.Create("get_workspace", "Default", null, null, null, client).Client);
        Assert.Equal(string.Empty, McpRequestRecorder.Create("get_workspace", "Default", null, null, null).Client);
    }

    [Theory]
    [InlineData("search_documents", """{"query":"sql"}""", "search_documents", "sql")]
    [InlineData("create_document", """{"title":"Plan","content":"x","kind":"plan"}""", "create_document", "Plan")]
    [InlineData("update_document", """{"path":"a/b.md","append":"x"}""", "update_document", "a/b.md")]
    [InlineData("get_workspace", "{}", "get_workspace", "")]
    public void Action_and_subject_describe_what_was_done(string tool, string json, string action, string subject)
    {
        var entry = McpRequestRecorder.Create(tool, "Default", Args(json), null, null);

        Assert.Equal(action, entry.Action);
        Assert.Equal(subject, entry.Subject);
    }
}
