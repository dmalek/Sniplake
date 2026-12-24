using Sniplake.Core.Settings;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Workspaces;

/// <summary>Turns what a workspace dialog collected into a workspace that is ready to use: its folder, its structure and its marker file.</summary>
public static class WorkspaceSetup
{
    /// <summary>
    /// Makes the <see cref="Workspace"/> for <paramref name="result"/> and prepares its folder (not added to the settings). A new
    /// workspace gets its folder and structure; an opened one keeps the identity in its marker file unless that id is already listed.
    /// </summary>
    /// <exception cref="IOException">The folder could not be prepared (also <see cref="UnauthorizedAccessException"/>, <see cref="ArgumentException"/>, <see cref="NotSupportedException"/>).</exception>
    public static async Task<Workspace> PrepareAsync(AppSettings settings, WorkspaceEditMode mode, WorkspaceEditResult result)
    {
        var workspace = new Workspace(result.Name, result.Path);
        if (mode == WorkspaceEditMode.New)
        {
            // The folder and its structure are made now, so a problem (no permission, bad path) shows up here and not at the next start.
            await new RootFolderService().EnsureStructureAsync(result.Path);
            await WorkspaceMarker.WriteAsync(result.Path, workspace.Id, workspace.Name, replace: true);
        }
        else
        {
            // An opened workspace keeps the identity it has in its marker file, unless that id is already in the list
            // (a copy of a folder that is listed): then the copy is a workspace of its own and gets its own id.
            var marker = await WorkspaceMarker.ReadAsync(result.Path);
            if (marker is { Id.Length: > 0 } && !settings.Workspaces.Any(w => w.Id == marker.Id))
            {
                workspace.Id = marker.Id;
            }

            await WorkspaceMarker.WriteAsync(result.Path, workspace.Id, workspace.Name, replace: marker?.Id != workspace.Id);
        }

        result.ApplyMcpOptions(workspace);
        return workspace;
    }
}
