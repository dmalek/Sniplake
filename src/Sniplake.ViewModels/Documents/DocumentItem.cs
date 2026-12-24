using Sniplake.Core.Localization;
using Sniplake.Core.Markdown;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.ViewModels.Documents;

/// <summary>One row of the document list.</summary>
public sealed class DocumentItem : DocumentRow
{
    public DocumentItem(Document document, string? reservedTag = null)
    {
        Title = document.Title;
        Path = document.RelativePath ?? document.Title;
        FolderPath = document.FolderPath;
        Updated = document.Updated;
        Tags = document.Tags;
        Flagged = document.Flagged;
        Status = DocumentStatusField.Get(document);
        StatusText = Status is { } status ? Loc.T($"status.{status.ToString().ToLowerInvariant()}") : string.Empty;
        UpdatedText = Updated?.ToString("d") ?? string.Empty;
        Preview = MarkdownPlainText.FirstLine(document.Content);
        StatusKey = DocumentStatusField.Key(DocumentStatusField.Get(document));
        ExpectReturn = DocumentStatusField.GetExpectReturn(document);
        IsClosed = DocumentStatusField.IsClosed(document);
        StaleText = DocumentStatusField.StaleDays(document, DateTime.Now, DocumentStatusField.DefaultStaleDays) is { } days
            ? Loc.F("status.stale", days)
            : string.Empty;
        TagTexts =
        [
            .. document.Tags
                .Select(t => new Editor.EditorTagItem(t, reservedTag is not null && string.Equals(t, reservedTag, StringComparison.CurrentCultureIgnoreCase)))
                .OrderBy(t => !t.IsAi), // the reserved tag first, with its sparkle
        ];
        Kind = DocumentKindField.Get(document);
    }

    /// <summary>A deleted document in the recycle bin: it has no file in the project, so it is listed but never opened.</summary>
    public DocumentItem(BinItem item)
    {
        Bin = item;
        Title = item.Title;
        Path = string.Empty;
        FolderPath = item.Location.Contains('/') ? item.Location[..item.Location.LastIndexOf('/')] : string.Empty;
        Updated = item.DeletedAt;
        Tags = [];
        TagTexts = [];
        Status = null;
        StatusText = string.Empty;
        StatusKey = string.Empty;
        StaleText = string.Empty;
        // The date of the deletion takes the place of the date, the original place of the preview.
        UpdatedText = item.DeletedAt is { } at ? Loc.F("bin.deletedAt", at.ToString("g")) : string.Empty;
        Preview = item.Location;
    }

    public override string Key => Bin is { } bin ? "bin:" + bin.BinId : "doc:" + Path;

    public override bool ShowsSameAs(DocumentRow other) =>
        other is DocumentItem item && item.Key == Key
        && item.Title == Title && item.FolderPath == FolderPath && item.Updated == Updated && item.UpdatedText == UpdatedText
        && item.Flagged == Flagged && item.Status == Status && item.StatusText == StatusText && item.StatusKey == StatusKey
        && item.Preview == Preview && item.ExpectReturn == ExpectReturn && item.IsClosed == IsClosed && item.StaleText == StaleText
        && item.Kind == Kind && item.IsMcpScope == IsMcpScope && item.TagTexts.SequenceEqual(TagTexts) && item.Tags.SequenceEqual(Tags);

    /// <summary>The recycle bin item behind a deleted document; null for an ordinary document.</summary>
    public BinItem? Bin { get; }

    public bool IsBin => Bin is not null;

    /// <summary>The type of the document (its own <c>_kind</c> field); null when it has none.</summary>
    public DocumentKind? Kind { get; }

    /// <summary>The first line of the text, as plain text (the second line of the medium and full views).</summary>
    public string Preview { get; }

    public bool HasPreview => Preview.Length > 0;

    /// <summary>The status as in the file (draft, editing, done, out, obsolete) for its colour.</summary>
    public string StatusKey { get; }

    public bool IsDraft => StatusKey == "draft";

    public bool IsEditing => StatusKey == "editing";

    public bool IsDone => StatusKey == "done";

    public bool IsOut => StatusKey == "out";

    public bool IsObsolete => StatusKey == "obsolete";

    /// <summary>An out document that is expected back: marked in the pill.</summary>
    public bool ExpectReturn { get; }

    public bool ShowReturnMark => IsOut && ExpectReturn;

    /// <summary>Obsolete, or out and not expected back: shown paler.</summary>
    public bool IsClosed { get; }

    /// <summary>"No changes for 45 days" for a draft or editing document that has gone quiet; empty otherwise.</summary>
    public string StaleText { get; }

    public bool IsStale => StaleText.Length > 0;

    /// <summary>The topic of a project document first, then the tags.</summary>
    public IReadOnlyList<Editor.EditorTagItem> TagTexts { get; }

    public bool HasTags => TagTexts.Count > 0;

    /// <summary>The document the AI focus is narrowed to (set by the list); it gets an "AI" badge.</summary>
    public bool IsMcpScope { get; set; }

    public string Title { get; }

    /// <summary>Path relative to <c>projects/</c>, using '/'.</summary>
    public string Path { get; }

    public string FolderPath { get; }

    public DateTime? Updated { get; }

    public IReadOnlyList<string> Tags { get; }

    public bool Flagged { get; }

    /// <summary>Only documents of a project have a status.</summary>
    public DocumentStatus? Status { get; }

    public string StatusText { get; }

    public bool HasStatus => Status is not null;

    public string UpdatedText { get; }
}
