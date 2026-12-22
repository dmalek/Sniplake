using Sniplake.Core.Storage;
using Sniplake.Core.Items;

namespace Sniplake.Core.Import;

/// <summary>Who started the import.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
public enum ImportInitiator
{
    App,
    Mcp,
}

/// <summary>One file to import, with the values that are only for it.</summary>
/// <param name="Title">Title for this file; without it the title comes from the file's header, its first heading or its name.</param>
/// <param name="Tags">Tags of this file, added to the shared ones.</param>
public sealed record ImportFile(
    IImportSource Source,
    string? Title = null,
    IReadOnlyList<string>? Tags = null);

/// <summary>
/// What to import and where. It means the same as creating an item (the same parameters, defaults and checks); only the text comes
/// from files. There is no status (the item starts with the default one) and no choice for a name that is taken (an existing item
/// is never replaced; the new one gets a numbered name).
/// </summary>
public sealed class ImportRequest
{
    /// <summary>One element for one file.</summary>
    public required IReadOnlyList<ImportFile> Files { get; init; }

    /// <summary>The project the documents go to.</summary>
    public required IItemTarget Target { get; init; }

    /// <summary>An existing folder inside the documents folder (inside the project for a project); never created.</summary>
    public required string Folder { get; init; }

    public required ImportInitiator Initiator { get; init; }

    /// <summary>Name of the workspace, for the import log.</summary>
    public string Workspace { get; init; } = string.Empty;

    /// <summary>Template by name or file name; null for the default of the folder.</summary>
    public string? Template { get; init; }

    /// <summary>true: the file is the whole document and the template gives only its fields; see <see cref="ItemDraft.Complete"/>.</summary>
    public bool? Complete { get; init; }

    /// <summary>The kind of every imported project document; null for none.</summary>
    public DocumentKind? Kind { get; init; }

    /// <summary>Tags for every file.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>The tag that marks what an assistant brought in (MCP); null for the application.</summary>
    public string? AccessTag { get; init; }

    /// <summary>The largest file accepted, in bytes.</summary>
    public long MaxFileBytes { get; init; } = ImportService.DefaultMaxFileBytes;
}

/// <summary>What happened to one file: the item it became, or why it did not.</summary>
/// <param name="Source">The file name (the full path is only in the import log).</param>
/// <param name="Path">Relative path of the new item; null when the file was not imported.</param>
/// <param name="Bytes">Size of the file; 0 when it could not be looked at.</param>
/// <param name="Headings">Number of headings in the text.</param>
/// <param name="Warnings">What was dropped or looks wrong; the file is imported anyway.</param>
/// <param name="Error">Why the file was not imported; null when it was.</param>
public sealed record ImportFileResult(
    string Source,
    string? Path,
    string? Title,
    long Bytes,
    int Headings,
    IReadOnlyList<string> Warnings,
    string? Error = null,
    ImportFailure? Failure = null,
    ItemRejection? Rejection = null)
{
    public bool Succeeded => Error is null;
}

/// <summary>One result per file, in the order of the request. A file that failed does not stop the others.</summary>
public sealed record ImportResult(IReadOnlyList<ImportFileResult> Files)
{
    public int Imported => Files.Count(f => f.Succeeded);

    public int Failed => Files.Count - Imported;
}
