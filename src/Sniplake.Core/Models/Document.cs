using System.Collections.Generic;

namespace Sniplake.Core.Models;

/// <summary>A Markdown document: header fields plus content. Corresponds to one <c>.md</c> file in the documents folder.</summary>
public sealed class Document
{
    /// <summary>Folder relative to the documents folder, using '/' as separator; empty for the top level.</summary>
    public string FolderPath { get; set; } = string.Empty;

    /// <summary>File name including <c>.md</c>; null until the document has been saved.</summary>
    public string? FileName { get; set; }

    public string Title { get; set; } = string.Empty;

    public List<string> Tags { get; set; } = new();

    public DateTime? Created { get; set; }

    public DateTime? Updated { get; set; }

    /// <summary>
    /// Who created the document: the name of the person (their profile) or of the application that wrote it through MCP.
    /// Null for a document saved before this existed; empty when the author gave no name. Not written to the file when empty.
    /// </summary>
    public string? CreatedBy { get; set; }

    /// <summary>Who saved the document last (same rules as <see cref="CreatedBy"/>); it follows <see cref="Updated"/>.</summary>
    public string? UpdatedBy { get; set; }

    /// <summary>
    /// Where the document lived before it was deleted (folders, file name), as written in <c>_location</c>.
    /// Set only for a document in the recycle bin; null for a live document.
    /// </summary>
    public string? Location { get; set; }

    /// <summary>A mark to find the document among many (the list can be filtered by it); it does not affect the order. Stored as <c>flagged: true</c>; absent when not flagged.</summary>
    public bool Flagged { get; set; }

    /// <summary>
    /// All other header fields in file order: custom fields (e.g. <c>projekt</c>) and fields this app does not
    /// know. Values are kept as parsed (string, list or map) and written back on save.
    /// </summary>
    public OrderedDictionary<string, object?> Fields { get; set; } = new();

    /// <summary>Last write time of the file when it was loaded or saved; used to notice changes made by others.</summary>
    public DateTime? FileLastWriteUtc { get; set; }

    /// <summary>Creation time of the file (file system); the fallback for <see cref="Created"/> when the header has none.</summary>
    public DateTime? FileCreatedUtc { get; set; }

    /// <summary>Markdown body, without the header.</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>
    /// True when the paths of a project document start inside the project and not at <c>projects/</c>:
    /// the MCP server, which reads one project as its root.
    /// </summary>
    public bool PathsRelativeToProject { get; set; }

    /// <summary>Unique key in the document index: the path relative to the documents folder.</summary>
    public string? IndexKey => RelativePath;

    /// <summary>Path relative to the documents folder with '/' separators, or null if not saved yet.</summary>
    public string? RelativePath => FileName is null
        ? null
        : FolderPath.Length == 0 ? FileName : FolderPath + "/" + FileName;
}
