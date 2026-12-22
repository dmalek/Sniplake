using System.Text.Json;
using ModelContextProtocol;

namespace Sniplake.Mcp;

/// <summary>
/// Parameters that are lists of text (tags; status of search_documents) also accept a single string, which clients often send. The schema still says
/// array; this only makes the call forgiving. Anything that is neither a string nor a list of strings is refused with a clear
/// message instead of the protocol's generic binding error. Done before the tool runs.
/// </summary>
public static class McpArrayArguments
{
    /// <summary>The list arguments of a tool. <c>status</c> is a list and exists only when searching; create_document and update_document have none.</summary>
    private static string[] ListArguments(string tool) => tool == "search_documents" ? ["status", "tags"] : ["tags"];
    // import_document has tags too (shared by all files); the tags of single files are inside files[].

    /// <exception cref="McpException">A list argument is neither a string nor a list of strings.</exception>
    public static void Normalize(string tool, IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null)
        {
            return;
        }

        foreach (var name in ListArguments(tool))
        {
            if (!arguments.TryGetValue(name, out var value))
            {
                continue;
            }

            switch (value.ValueKind)
            {
                case JsonValueKind.Null or JsonValueKind.Undefined:
                    break;
                case JsonValueKind.String:
                    arguments[name] = JsonSerializer.SerializeToElement(new[] { value.GetString() });
                    break;
                case JsonValueKind.Array when value.EnumerateArray().All(v => v.ValueKind == JsonValueKind.String):
                    break;
                default:
                    throw new McpException($"{name} must be a list of strings, e.g. [\"one\", \"two\"], or a single string.");
            }
        }
    }
}
