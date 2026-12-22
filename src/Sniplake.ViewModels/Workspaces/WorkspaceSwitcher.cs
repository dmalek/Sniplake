using Sniplake.ViewModels.Editor;

namespace Sniplake.ViewModels.Workspaces;

/// <summary>
/// Loads the workspace that is active in the settings into the running application. What is open from the old one is closed first
/// (unsaved text is saved, or the switch stops), so nothing of it stays on screen.
/// </summary>
public sealed class WorkspaceSwitcher(WorkspaceContext workspace, DocumentEditorViewModel? editor, IEditorWindowService windows)
{
    /// <summary>True when the active workspace is loaded now; false when something could not be closed or saved, or the load failed.</summary>
    public async Task<bool> SwitchAsync()
    {
        if (!await windows.SaveAndCloseAsync(_ => true))
        {
            return false;
        }

        if (editor is not null)
        {
            await editor.OpenPathAsync(null);
            if (editor.HasDocument)
            {
                return false; // its text could not be saved
            }
        }

        return (await workspace.LoadAsync()).Succeeded;
    }
}
