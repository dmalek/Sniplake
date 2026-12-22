namespace Sniplake.ViewModels.Navigation;

/// <summary>What the main navigation can show or open. The first group are sections of the form, the last three are actions (dialogs).</summary>
public enum MainSection
{
    /// <summary>Documents that are read and refined (the <c>projects/</c> folder).</summary>
    Projects,

    /// <summary>The advanced search page.</summary>
    Search,

    Templates,

    /// <summary>The actions (ready-made prompts) of the workspace.</summary>
    Actions,

    /// <summary>The request log of the AI assistants (also available as a window of its own).</summary>
    AiLog,

    /// <summary>The import log (also available as a window of its own).</summary>
    ImportLog,

    Workspaces,
    Settings,
    User,

    /// <summary>Only from the File menu (not an item of the navigation): the settings of the active workspace.</summary>
    WorkspaceSettings,

    /// <summary>Only from the File menu: the dialog for a new workspace.</summary>
    NewWorkspace,
}
