namespace Sniplake.Core.Settings;

/// <summary>
/// The tag that documents created by the user get at once, so the MCP server may edit them. Set from settings by the
/// settings applier (null = documents are not tagged automatically); does not store anything itself.
/// </summary>
public sealed class McpAutoTag
{
    private volatile string? _tag;

    private volatile string? _switchTag;

    public string? Tag => _tag;

    /// <summary>The tag the user may switch on a document by hand; set while MCP is on for the active workspace (editing need not be allowed).</summary>
    public string? SwitchTag => _switchTag;

    /// <summary>The tags for display: the MCP tag, if present, comes first; the rest keep their order. The stored order is not touched.</summary>
    public List<string> McpFirst(IEnumerable<string> tags)
    {
        var list = tags.ToList();
        if (_switchTag is { } tag)
        {
            var index = list.FindIndex(t => string.Equals(t, tag, StringComparison.CurrentCultureIgnoreCase));
            if (index > 0)
            {
                var found = list[index];
                list.RemoveAt(index);
                list.Insert(0, found);
            }
        }
        return list;
    }

    /// <summary>Active only while MCP and editing are on for the active workspace, the workspace asks for it and the tag is usable.</summary>
    public void Apply(AppSettings settings)
    {
        var workspace = WorkspaceCatalog.GetActive(settings);
        _switchTag = workspace is { McpEnabled: true } ? McpSettingsRules.NormalizeTag(settings.McpDocumentTag) : null;
        _tag = workspace is { McpEnabled: true, McpAllowEdit: true, McpTagNewDocuments: true }
            ? McpSettingsRules.NormalizeTag(settings.McpDocumentTag)
            : null;
    }
}
