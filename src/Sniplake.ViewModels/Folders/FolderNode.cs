using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Sniplake.Core.Localization;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Folders;

public enum FolderNodeKind
{
    /// <summary>The top of the projects tree ("Projects"): it holds the projects and no documents of its own.</summary>
    ProjectsRoot,

    /// <summary>A first-level folder of <c>projects/</c>.</summary>
    Project,

    /// <summary>Any other folder: a subfolder of a project.</summary>
    Folder,

    /// <summary>Virtual: the documents that lie directly in a project's own folder, outside every folder ("General").</summary>
    Unsorted,

    /// <summary>Virtual: every document of a project that is out and expected back ("Out for").</summary>
    Out,

    /// <summary>Virtual: the out documents of a project that went for one purpose (under <see cref="Out"/>).</summary>
    OutGroup,

    /// <summary>Virtual: the deleted documents of a project that has a recycle bin ("Recycle Bin").</summary>
    Bin,
}

/// <summary>A node of the folder tree.</summary>
public sealed partial class FolderNode : ObservableObject
{
    public FolderNode(FolderNodeKind kind, string title, string path)
    {
        Kind = kind;
        Title = title;
        Path = path;
    }

    public FolderNodeKind Kind { get; }

    /// <summary>The purpose an <see cref="FolderNodeKind.OutGroup"/> collects (empty: the documents without one).</summary>
    public string? OutPurpose { get; init; }

    /// <summary>
    /// A view over the documents of a project, nothing on disk: it has the path of its project, so <see cref="Key"/> is what tells it
    /// from the project's folder.
    /// </summary>
    public bool IsVirtual => Kind is FolderNodeKind.Unsorted or FolderNodeKind.Out or FolderNodeKind.OutGroup or FolderNodeKind.Bin;

    /// <summary>The recycle bin of a project: its items are restored or deleted for good, and the bin can be emptied.</summary>
    public bool IsBin => Kind == FolderNodeKind.Bin;

    /// <summary>Tells every node apart: the path for a folder, the path with the kind (and purpose) for a virtual node.</summary>
    public string Key => IsVirtual ? $"{Path}\u001f{Kind}\u001f{OutPurpose}" : Path;

    /// <summary>A document can be made in the folder or in "General"; not in the "Projects" node or an "Out" view.</summary>
    public bool CanCreateDocumentIn => !IsProjectsRoot && Kind is not (FolderNodeKind.Out or FolderNodeKind.OutGroup or FolderNodeKind.Bin);

    public string Title { get; }

    /// <summary>Path relative to <c>projects/</c>, using '/'.</summary>
    public string Path { get; }

    // ---- The AI (MCP) focus: set by ApplyFocus when the projects tree is built --------------------------------------

    /// <summary>The project the MCP server is locked to.</summary>
    public bool IsMcpFocus { get; set; }

    /// <summary>The folder the locked focus is narrowed to.</summary>
    public bool IsMcpScope { get; set; }

    /// <summary>The node lies on the way from the locked project to the narrowed folder: the tree colours the path.</summary>
    public bool IsMcpScopePath { get; set; }

    /// <summary>The locked project while its focus is narrowed to a folder or document.</summary>
    public bool HasMcpScope { get; set; }

    /// <summary>The focus can be narrowed to this folder (it lies in the locked project, or no project is locked yet).</summary>
    public bool CanSetScope { get; set; }

    /// <summary>A project the lock can be put on.</summary>
    public bool ShowSetFocus => IsProject && !IsMcpFocus && !IsDisabled;

    public bool ShowRemoveFocus => IsMcpFocus;

    public bool ShowSetScope => CanSetScope && !IsMcpScope;

    /// <summary>On the narrowed folder, and on the locked project while it is narrowed: widen it back to the project.</summary>
    public bool ShowRemoveScope => IsMcpScope || (IsMcpFocus && HasMcpScope);

    /// <summary>Rename, move or delete applies (the separator before them shows only then).</summary>
    public bool ShowEditItems => CanRename || CanMove || CanDelete;

    /// <summary>Any of the focus entries of the context menu applies (the separator after them shows only then).</summary>
    public bool ShowFocusItems => ShowSetFocus || ShowRemoveFocus || ShowSetScope || ShowRemoveScope;

    /// <summary>The mark next to the locked project and the narrowed folder.</summary>
    public bool ShowFocusMark => IsMcpFocus || IsMcpScope;

    /// <summary>The project this node belongs to (the first folder of its path); empty for the "Projects" node.</summary>
    public string ProjectName => IsProjectsRoot ? string.Empty : Path.Contains('/') ? Path[..Path.IndexOf('/')] : Path;

    public ObservableCollection<FolderNode> Children { get; } = [];

    /// <summary>
    /// The documents that lie directly in this folder, not in its subfolders (each folder counts its own). In the projects only
    /// the active ones count: obsolete documents and ones handed off for good are left out.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText))]
    private int _documentCount;

    /// <summary>The count shown beside the title; empty when the folder holds no document itself, and for a project (it lists none).</summary>
    public string CountText => DocumentCount > 0 && Kind != FolderNodeKind.Project ? DocumentCount.ToString() : string.Empty;

    /// <summary>The folder's own properties (in the project's <c>.sniplake-project.json</c>); null for a node that is not a folder inside a project or has none.</summary>
    public FolderInfo? Info { get; set; }

    private FolderInfo? OwnInfo => Kind == FolderNodeKind.Folder ? Info : null;

    /// <summary>The description of the folder, shown as its tip; null when it has none.</summary>
    public string? Description => OwnInfo?.Description;

    /// <summary>The colour the person gave the icon (<c>#RRGGBB</c>); the view then draws the icon in it instead of the colour of the theme.</summary>
    public string? CustomColor => OwnInfo?.Color;

    public bool HasCustomColor => CustomColor is not null;

    public bool HasStyledColor => CustomColor is null;

    /// <summary>Name of the icon; the view maps it to a drawing.</summary>
    public string Icon => Kind switch
    {
        FolderNodeKind.ProjectsRoot => "box-multiple",
        FolderNodeKind.Project => "box",
        // The icons of the Windows app: an arrow in for "General", an arrow out for "Out for"; a purpose is a plain folder.
        FolderNodeKind.Unsorted => "arrow-enter",
        FolderNodeKind.Out => "arrow-exit",
        FolderNodeKind.Bin => "delete",
        FolderNodeKind.Folder when FolderIcons.Normalize(OwnInfo?.Icon) is { } own => own,
        _ => KindIcons.Generic,
    };

    /// <summary>Name of the colour of the icon (the view maps it to a brush of the theme); empty keeps the text colour.</summary>
    public string IconColor => Kind switch
    {
        FolderNodeKind.ProjectsRoot or FolderNodeKind.Project => "accent",
        FolderNodeKind.Folder => "folder",
        FolderNodeKind.Unsorted => "done",
        FolderNodeKind.Out or FolderNodeKind.OutGroup => "out",
        FolderNodeKind.Bin => "obsolete",
        _ => string.Empty,
    };

    /// <summary>The "Projects" node above the projects.</summary>
    public bool IsProjectsRoot => Kind == FolderNodeKind.ProjectsRoot;

    public bool IsProject => Kind == FolderNodeKind.Project;

    /// <summary>A project can be made (new, or from an existing folder) on the "Projects" node.</summary>
    public bool CanCreateProjectIn => IsProjectsRoot;

    /// <summary>A project whose folder is outside the workspace: it can be taken out of the workspace or renamed (only the name it is used under), not deleted.</summary>
    public bool IsExternal { get; set; }

    public bool ShowRemoveFromWorkspace => IsProject && IsExternal;

    /// <summary>The project is switched off: only its name is listed.</summary>
    public bool IsDisabled { get; set; }

    /// <summary>The title as shown in the tree: a switched-off project says so in brackets.</summary>
    public string DisplayTitle => IsProject && IsDisabled
        ? $"{Title} ({Loc.T("tree.projectOff")})"
        : Title;

    /// <summary>A project or a folder of a project is a real folder that the file manager can show.</summary>
    public bool CanShowInExplorer => Kind is FolderNodeKind.Project or FolderNodeKind.Folder;

    /// <summary>The properties dialog is for the folders inside a project.</summary>
    public bool CanEditProperties => Kind == FolderNodeKind.Folder;

    public bool ShowDisable => IsProject && !IsDisabled;

    /// <summary>The project the AI tools are locked to cannot be switched off (the entry is shown but disabled).</summary>
    public bool CanDisable => !IsMcpFocus;

    public bool ShowEnable => IsProject && IsDisabled;

    /// <summary>A project or any other folder can be renamed.</summary>
    public bool CanRename => Kind is FolderNodeKind.Project or FolderNodeKind.Folder;

    /// <summary>Only a plain folder can be moved: a project stays at the top.</summary>
    public bool CanMove => Kind == FolderNodeKind.Folder;

    public bool CanDelete => (Kind is FolderNodeKind.Project && !IsExternal) || Kind is FolderNodeKind.Folder;

    /// <summary>A folder can be made inside a project or inside another folder.</summary>
    public bool CanCreateFolderIn => Kind is FolderNodeKind.Project or FolderNodeKind.Folder;

    [ObservableProperty]
    private bool _isExpanded;
}
