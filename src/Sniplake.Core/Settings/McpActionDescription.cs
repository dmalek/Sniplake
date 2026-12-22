using Sniplake.Core.Localization;

namespace Sniplake.Core.Settings;

/// <summary>
/// Says in plain words what a request did ("Searching documents: sql"). The log stores a language-neutral action key plus
/// the subject (search words, title, path), and the text is made in the language of the app when it is shown.
/// </summary>
public static class McpActionDescription
{
    /// <summary>The action key for a tool call: the tool name (entries written before the tools were renamed keep theirs).</summary>
    public static string ActionFor(string tool) => tool ?? string.Empty;

    /// <summary>The part of the request the action is about: search words, a title, a path, a folder; empty when there is none.</summary>
    public static string SubjectFor(string tool, Func<string, string?> argument)
    {
        var names = tool switch
        {
            "search_documents" => new[] { "query", "folder" },
            "get_document" or "update_document" or "render_document" => new[] { "path" },
            "create_document" => new[] { "title" },
            "import_document" => new[] { "folder" },
            "create_folder" => new[] { "folder" },
            "list_folders" => new[] { "folder" },
            "get_template" => new[] { "template" },
            "get_action" => new[] { "name" },
            "focus_project" => new[] { "project" },
            _ => [],
        };
        return names.Select(argument).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;
    }

    /// <summary>The sentence for an entry, in the current language; entries written before the action was recorded get the tool name.</summary>
    public static string Text(McpRequestEntry entry)
    {
        if (entry.Action.Length == 0)
        {
            return entry.Tool;
        }

        // Entries written before the tools were renamed (item → document) and before the area was removed ("search_items.projects").
        var dot = entry.Action.IndexOf('.');
        var action = (dot > 0 ? entry.Action[..dot] : entry.Action).Replace("_item", "_document", StringComparison.Ordinal);
        var key = "mcpAction." + action;
        var text = Loc.T(key);
        if (text == key)
        {
            return entry.Tool;
        }

        return entry.Subject.Length > 0 ? $"{text}: {entry.Subject}" : text;
    }
}
