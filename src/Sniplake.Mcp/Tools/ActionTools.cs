using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Sniplake.Core.Actions;

namespace Sniplake.Mcp.Tools;

/// <summary>
/// The actions of the workspace (Markdown files in <c>actions/</c>): ready-made prompts the user keeps. The assistant can only
/// read them; adding or changing an action is the user's alone.
/// </summary>
[McpServerToolType]
public sealed class ActionTools
{
    private readonly McpContext _context;

    public ActionTools(McpContext context)
    {
        _context = context;
    }

    [McpServerTool(Name = "list_actions", ReadOnly = true)]
    [Description("Lists the user's actions: ready-made prompts for working on documents (name, title, folder). Read one with get_action. "
                 + "Use an action only when the user asks for it; you cannot add or change actions.")]
    public async Task<string> ListActions(CancellationToken cancellationToken = default)
    {
        var services = await _context.RequireServicesAsync(cancellationToken);
        var actions = await LoadAsync(services, cancellationToken);

        return ToolOutput.Json(new
        {
            actions = actions.Select(a => new { name = a.PromptName, title = a.Title, folder = a.FolderPath }).ToList(),
        });
    }

    [McpServerTool(Name = "get_action", ReadOnly = true)]
    [Description("Reads an action: the instructions the user wrote for it. Follow them on the documents the user names, with the usual tools.")]
    public async Task<string> GetAction(
        [Description("Name of the action as list_actions gives it (the title, or folder/title when titles repeat).")] string name,
        CancellationToken cancellationToken = default)
    {
        var services = await _context.RequireServicesAsync(cancellationToken);
        var actions = await LoadAsync(services, cancellationToken);

        var wanted = (name ?? string.Empty).Trim();
        var found = actions.FirstOrDefault(a => string.Equals(a.PromptName, wanted, StringComparison.CurrentCultureIgnoreCase))
                    ?? actions.FirstOrDefault(a => string.Equals(a.Title, wanted, StringComparison.CurrentCultureIgnoreCase))
                    ?? throw new McpException($"There is no action '{wanted}'. Use list_actions to see the actions.");

        return ToolOutput.Json(new { name = found.PromptName, title = found.Title, folder = found.FolderPath, instructions = found.Instructions });
    }

    private static async Task<List<ActionItem>> LoadAsync(RootServices services, CancellationToken cancellationToken)
    {
        var root = await services.LoadActionsAsync(cancellationToken);
        var result = new List<ActionItem>();
        Collect(root, result);
        return result;
    }

    private static void Collect(ActionFolder folder, List<ActionItem> result)
    {
        result.AddRange(folder.Actions);
        foreach (var child in folder.Folders)
        {
            Collect(child, result);
        }
    }
}
