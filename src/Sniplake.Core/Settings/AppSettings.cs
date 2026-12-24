namespace Sniplake.Core.Settings;

/// <summary>User settings persisted to %AppData%\Sniplake\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>
    /// Root data folder of the active workspace; null until chosen on first run. It is worked out from
    /// <see cref="ActiveWorkspace"/> and not stored (see <see cref="WorkspaceCatalog"/>).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? RootFolder => WorkspaceCatalog.GetActive(this)?.Path;

    /// <summary>The person using Sniplake (see <see cref="CurrentUser"/>); empty until they introduce themselves.</summary>
    public UserProfile Profile { get; set; } = new();

    /// <summary>All configured workspaces (name + root folder).</summary>
    public List<Workspace> Workspaces { get; set; } = [];

    /// <summary>Name of the workspace in use.</summary>
    public string? ActiveWorkspace { get; set; }

    /// <summary>True (default): closing the main window hides it and Sniplake keeps running in the tray. False: closing it exits the application.</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>Days a deleted project document stays in its project's recycle bin before it is deleted for good; 0 = never.</summary>
    public int RecycleBinDays { get; set; } = 30;

    /// <summary>
    /// Status filter that the document list and the search page start with: false (default) hides closed documents ("Current only"),
    /// true lists all of them ("Any status"). Only the user interface uses it; the MCP server is not affected.
    /// </summary>
    public bool DefaultFilterAnyStatus { get; set; }

    /// <summary>
    /// The status filter the document list and the search page start with: a value of <c>StatusFilters</c> (<c>!out</c> = open,
    /// <c>!obsolete</c> = open and finished), the key of one status, or empty for any status. Null in settings saved before
    /// this choice existed: <see cref="DefaultFilterAnyStatus"/> then decides (see <c>StatusFilters.Resolve</c>).
    /// </summary>
    public string? DefaultStatusFilter { get; set; }

    /// <summary>UI language code (see <c>Loc.Languages</c>); English by default. Applied after a restart.</summary>
    public string Language { get; set; } = "en";

    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>How documents look in the preview (fonts, spacing, quotes, tables).</summary>
    public Markdown.MarkdownTheme PreviewTheme { get; set; } = Markdown.MarkdownTheme.Default;


    /// <summary>Width of the folder tree column of the main window (device independent pixels).</summary>
    public double DocumentsTreeWidth { get; set; } = 240;

    /// <summary>Width of the document list column of the main window.</summary>
    public double DocumentsListWidth { get; set; } = 300;

    /// <summary>The navigation on the left shows only icons (a rail) instead of icons and names.</summary>
    public bool NavigationCompact { get; set; }

    /// <summary>Width of the right side panel of the main window (device independent pixels).</summary>
    public double SidePanelWidth { get; set; } = 300;

    /// <summary>Key of the card open in the side panel of the main window ("mcp", "shared"); empty when the panel is closed.</summary>
    public string SidePanelTab { get; set; } = string.Empty;

    /// <summary>Density of the item list in the main window: 0 compact (title), 1 medium (title + preview), 2 full (title + preview + details).</summary>
    public int ListViewMode { get; set; } = 1;

    /// <summary>How the list of project documents is grouped: 0 not at all, 1 by type, 2 by status.</summary>
    public int ListGrouping { get; set; } = 1;

    /// <summary>Mode a document opens in (see <see cref="DocumentOpenMode"/>).</summary>
    public DocumentOpenMode DocumentOpenMode { get; set; } = DocumentOpenMode.BlockEdit;

    /// <summary>True (default): a changed document is saved by itself a moment after the last change and when the editor loses the focus. Templates and actions are always saved by hand.</summary>
    public bool AutoSave { get; set; } = true;

    /// <summary>Whether documents and folders can be moved by dragging them in the main window (off by default; the "Move…" menu always works).</summary>
    public bool AllowDragDrop { get; set; }

    /// <summary>Width (device independent pixels) the main window gets when it is snapped to a screen edge with Win+Left/Right; 0 keeps Windows' half-screen width.</summary>
    public double DockedWindowWidth { get; set; } = 400;

    /// <summary>Whether the main window was maximized when it was last used; it opens that way again.</summary>
    public bool WindowMaximized { get; set; }

    /// <summary>Position (screen pixels) and size (device independent pixels) of the main window when it is not maximized; a width or height of 0 means never saved.</summary>
    public int WindowX { get; set; }

    public int WindowY { get; set; }

    public double WindowWidth { get; set; }

    public double WindowHeight { get; set; }

    /// <summary>Widths the user gave the resizable panes of the main window by dragging a splitter, by pane id.</summary>
    public Dictionary<string, double> PaneWidths { get; set; } = [];

    /// <summary>
    /// Tag of the documents the MCP server creates and may change; empty means it may not write at all. Shared by all
    /// workspaces; whether the server may use, create in or edit a workspace is stored on the <see cref="Workspace"/>.
    /// </summary>
    public string McpDocumentTag { get; set; } = "AI";

    /// <summary>The largest file an import accepts, in MB; one setting for the application and the MCP server. Zero or less means the default.</summary>
    public int ImportMaxFileMb { get; set; } = 10;

    /// <summary>The import size limit in bytes (the default when the setting is not a positive number).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public long ImportMaxFileBytes => ImportMaxFileMb > 0 ? ImportMaxFileMb * 1024L * 1024 : Import.ImportService.DefaultMaxFileBytes;

    /// <summary>Master switch of sharing documents on the local network. Off by default; while it is off Sniplake never listens.</summary>
    public bool NetworkSharingEnabled { get; set; }

    /// <summary>TCP port of the sharing server.</summary>
    public int NetworkSharingPort { get; set; } = 8765;

    /// <summary>True: links contain the IP address of this computer; false: its name.</summary>
    public bool NetworkSharingUseIpAddress { get; set; }

    /// <summary>Minutes a new link works (0: no expiry).</summary>
    public int NetworkSharingDefaultExpiryMinutes { get; set; } = 5;

    /// <summary>Remove all links when the application exits.</summary>
    public bool NetworkSharingRevokeOnExit { get; set; }

}
