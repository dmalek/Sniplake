using Sniplake.Core.Settings;

namespace Sniplake.Core.Actions;

/// <summary>
/// What the Actions menu needs from the settings, known without reading them: whether MCP is on for the active workspace
/// (an action is a prompt for an assistant that works through MCP). Set by the settings applier.
/// </summary>
public sealed class ActionsState
{
    private volatile bool _mcpOn;

    public bool McpOn => _mcpOn;

    public void Apply(AppSettings settings)
    {
        _mcpOn = WorkspaceCatalog.GetActive(settings) is { McpEnabled: true };
    }
}
