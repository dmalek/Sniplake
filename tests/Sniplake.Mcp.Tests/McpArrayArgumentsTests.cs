using System.Text.Json;
using ModelContextProtocol;

namespace Sniplake.Mcp.Tests;

public class McpArrayArgumentsTests
{
    private static Dictionary<string, JsonElement> Args(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;

    [Fact]
    public void A_single_string_becomes_a_list()
    {
        var args = Args("""{"status": "draft", "tags": "sql"}""");

        McpArrayArguments.Normalize("search_documents", args);

        Assert.Equal(JsonValueKind.Array, args["status"].ValueKind);
        Assert.Equal(["draft"], args["status"].EnumerateArray().Select(v => v.GetString()).ToList());
        Assert.Equal(["sql"], args["tags"].EnumerateArray().Select(v => v.GetString()).ToList());
    }

    [Fact]
    public void A_list_of_strings_null_and_missing_arguments_stay_as_they_are()
    {
        var args = Args("""{"status": ["draft", "done"], "tags": null, "query": "x"}""");

        McpArrayArguments.Normalize("search_documents", args);

        Assert.Equal(2, args["status"].GetArrayLength());
        Assert.Equal(JsonValueKind.Null, args["tags"].ValueKind);
        McpArrayArguments.Normalize("search_documents", null);
        McpArrayArguments.Normalize("search_documents", Args("{}"));
    }

    [Theory]
    [InlineData("""{"status": 3}""", "status")]
    [InlineData("""{"tags": {"a": 1}}""", "tags")]
    [InlineData("""{"status": ["draft", 1]}""", "status")]
    public void Anything_else_is_refused_with_a_clear_message(string json, string name)
    {
        var ex = Assert.Throws<McpException>(() => McpArrayArguments.Normalize("search_documents", Args(json)));

        Assert.Contains($"{name} must be a list of strings", ex.Message);
    }

    [Theory]
    [InlineData("update_document")]
    [InlineData("create_document")]
    public void Status_stays_text_for_tools_that_set_one_status(string tool)
    {
        var args = Args("""{"status": "obsolete", "tags": "sql"}""");

        McpArrayArguments.Normalize(tool, args);

        Assert.Equal(JsonValueKind.String, args["status"].ValueKind);
        Assert.Equal(JsonValueKind.Array, args["tags"].ValueKind);
    }
}
