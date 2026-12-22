namespace Sniplake.ViewModels;

public enum WorkspaceLoadError
{
    None,

    /// <summary>First run and the default folder could not be created.</summary>
    DefaultFolderFailed,

    /// <summary>The saved root folder no longer exists.</summary>
    RootMissing,

    /// <summary>The folder could not be prepared (access denied, I/O error).</summary>
    Failed,
}

public sealed record WorkspaceLoadResult(WorkspaceSession? Session, WorkspaceLoadError Error, string? Detail = null)
{
    public bool Succeeded => Session is not null;
}
