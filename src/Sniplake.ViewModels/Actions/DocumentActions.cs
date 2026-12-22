using Sniplake.Core.Actions;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Settings;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;

namespace Sniplake.ViewModels.Actions;

/// <summary>
/// What the Actions menu of a document offers: <see cref="Catalog"/> is the menu (folders and actions), or null with
/// <see cref="Reason"/> saying why there is none (null when there is nothing to show at all, for example no document is chosen).
/// </summary>
public sealed record ActionMenu(ActionFolder? Catalog, string? Reason);

/// <summary>
/// The Actions menu in the context menu of a document, as in the Windows app: the actions of the workspace (the files of
/// <c>actions/</c>, in submenus that follow their folders), and choosing one shows the prompt for the chosen document in a dialog
/// from which it is copied into an AI chat.
/// </summary>
public sealed class DocumentActions
{
    private readonly WorkspaceContext _workspace;
    private readonly DocumentListPaneViewModel _list;
    private readonly IDialogService _dialogs;

    public DocumentActions(WorkspaceContext workspace, DocumentListPaneViewModel list, IDialogService dialogs)
    {
        _workspace = workspace;
        _list = list;
        _dialogs = dialogs;
    }

    public string MenuLabel { get; } = Loc.T("actions.menu");

    /// <summary>The menu for the chosen document. An action is a prompt for an assistant that works through MCP, so it needs MCP on.</summary>
    public async Task<ActionMenu> LoadAsync()
    {
        if (_list.SelectedItem is not { IsBin: false } || _workspace.Current is not { } session)
        {
            return new ActionMenu(null, null);
        }

        if (WorkspaceCatalog.GetActive(session.Settings) is not { McpEnabled: true })
        {
            return new ActionMenu(null, Loc.T("actions.menuNoMcp"));
        }

        var catalog = await ActionCatalog.LoadAsync(session.Paths, new DocumentSerializer());
        return catalog.IsEmpty ? new ActionMenu(null, Loc.T("actions.menuNone")) : new ActionMenu(catalog, null);
    }

    /// <summary>Builds the prompt of an action for the chosen document and shows it, ready to be copied.</summary>
    public async Task RunAsync(ActionItem action)
    {
        var items = _list.SelectedItems.Where(i => !i.IsBin).ToList();
        if (items.Count == 0 && _list.SelectedItem is { IsBin: false } single)
        {
            items.Add(single);
        }

        if (items.Count == 0 || _workspace.Current is not { } session)
        {
            return;
        }

        var all = (await session.ProjectDocuments.LoadAllAsync()).Documents;
        var selected = items
            .Select(item => all.FirstOrDefault(d => string.Equals(d.RelativePath, item.Path, StringComparison.OrdinalIgnoreCase)))
            .OfType<Document>()
            .ToList();
        if (selected.Count == 0)
        {
            return;
        }

        var prompt = ActionPromptBuilder.Build(
            action.PromptName, ActionPromptBuilder.DocumentNames(selected, all), ActionPromptBuilder.ProjectOf(selected[0]));
        await _dialogs.ShowCopyTextAsync(Loc.F("actions.dialog.title", action.Title), Loc.T("actions.dialog.desc"), prompt);
    }
}
