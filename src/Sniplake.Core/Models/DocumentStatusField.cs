namespace Sniplake.Core.Models;

/// <summary>Where a project document is in its life. Only documents in <c>projects/</c> have a status.</summary>
public enum DocumentStatus
{
    /// <summary>An idea or a start; not being worked on yet. The status of a document without a status field.</summary>
    Draft,

    /// <summary>Being worked on.</summary>
    Editing,

    /// <summary>Finished; the document stays here and is valid.</summary>
    Done,

    /// <summary>
    /// Handed off: the document is not being written here any more (see <see cref="HandOff"/>). With an expected return it
    /// stays the source of truth; without one the truth is elsewhere and the document counts as closed.
    /// </summary>
    Out,

    /// <summary>Outdated (newer documents came from it, or it no longer matters); closed, the truth is in another document, so nothing should rely on it.</summary>
    Obsolete,
}

/// <summary>Where a document went and whether it comes back. All parts are optional.</summary>
/// <param name="For">Why it went (review, development, documentation...).</param>
/// <param name="To">Where it went (a person, a ticket, a link); free text.</param>
/// <param name="ExpectReturn">Only <c>true</c> is stored; anything else means it will not come back.</param>
public sealed record HandOff(string? For, string? To, bool ExpectReturn);

/// <summary>
/// The status of a project document, kept in the reserved header fields <see cref="FieldName"/> and, for
/// <see cref="DocumentStatus.Out"/>, <see cref="OutForFieldName"/>, <see cref="OutToFieldName"/> and
/// <see cref="OutReturnFieldName"/>, like the id. Values in the file are English and lower case (<c>draft</c>,
/// <c>editing</c>, <c>done</c>, <c>out</c>, <c>obsolete</c>) whatever the language of the interface. A document without the field,
/// or with a value that is not one of these (an old <c>moved</c> too), reads as <see cref="DocumentStatus.Draft"/>; the field is written only
/// when the status is changed, and only by the user or by the assistant (never by the app on its own).
/// </summary>
public static class DocumentStatusField
{
    /// <summary>Reserved header field holding the status; it is not shown as a normal field.</summary>
    public const string FieldName = "_status";

    /// <summary>Reserved header field: why an <see cref="DocumentStatus.Out"/> document went (free text).</summary>
    public const string OutForFieldName = "_outFor";

    /// <summary>Reserved header field: where an <see cref="DocumentStatus.Out"/> document went (free text).</summary>
    public const string OutToFieldName = "_outTo";

    /// <summary>Reserved header field: <c>true</c> when an <see cref="DocumentStatus.Out"/> document is expected back.</summary>
    public const string OutReturnFieldName = "_outReturn";

    /// <summary>How many days without a change make a draft or an editing document look forgotten.</summary>
    public const int DefaultStaleDays = 30;

    /// <summary>Longest text kept in <see cref="OutForFieldName"/> and <see cref="OutToFieldName"/>.</summary>
    public const int MaxOutTextLength = 500;

    // The order in which the status fields are written, right after the id.
    private static readonly string[] Order = [DocumentId.FieldName, FieldName, OutForFieldName, OutToFieldName, OutReturnFieldName];

    /// <summary>The name of the status as written in the file and used by the assistant.</summary>
    public static string Key(DocumentStatus status) => status.ToString().ToLowerInvariant();

    /// <summary>The name of the status in the language of the interface.</summary>
    public static string Label(DocumentStatus status) => Localization.Loc.T("status." + Key(status));

    /// <summary>Reads a status by its name (any letter case); false for anything that is not one of the five.</summary>
    public static bool TryParse(string? text, out DocumentStatus status)
    {
        status = DocumentStatus.Draft;
        return text is not null
               && Enum.TryParse(text.Trim(), ignoreCase: true, out status)
               && Enum.IsDefined(status)
               && !int.TryParse(text.Trim(), out _);
    }

    /// <summary>The status of the document: <see cref="DocumentStatus.Draft"/> without a valid field.</summary>
    public static DocumentStatus Get(Document document) =>
        document.Fields.TryGetValue(FieldName, out var raw) && TryParse(raw?.ToString(), out var status)
            ? status
            : DocumentStatus.Draft;

    /// <summary>Why the document went out, or null (only an <see cref="DocumentStatus.Out"/> document has it).</summary>
    public static string? GetOutFor(Document document) => GetOutText(document, OutForFieldName);

    /// <summary>Where the document went, or null (only an <see cref="DocumentStatus.Out"/> document has it).</summary>
    public static string? GetOutTo(Document document) => GetOutText(document, OutToFieldName);

    /// <summary>True for an <see cref="DocumentStatus.Out"/> document that is expected back (<c>_outReturn: true</c>).</summary>
    public static bool GetExpectReturn(Document document) =>
        Get(document) == DocumentStatus.Out
        && document.Fields.TryGetValue(OutReturnFieldName, out var raw)
        && (raw is true || (raw is string text && text.Trim().Equals("true", StringComparison.OrdinalIgnoreCase)));

    /// <summary>The hand-off of an <see cref="DocumentStatus.Out"/> document, or null for any other.</summary>
    public static HandOff? GetHandOff(Document document) =>
        Get(document) == DocumentStatus.Out ? new HandOff(GetOutFor(document), GetOutTo(document), GetExpectReturn(document)) : null;

    /// <summary>
    /// True when nothing should rely on the document and it is not shown unless asked for: a
    /// <see cref="DocumentStatus.Obsolete"/> one, or an <see cref="DocumentStatus.Out"/> one that is not expected back.
    /// </summary>
    public static bool IsClosed(Document document) => IsClosed(Get(document), GetExpectReturn(document));

    /// <inheritdoc cref="IsClosed(Document)"/>
    public static bool IsClosed(DocumentStatus status, bool expectReturn) =>
        status == DocumentStatus.Obsolete || (status == DocumentStatus.Out && !expectReturn);

    /// <summary>
    /// True when the document has left for good: <see cref="DocumentStatus.Out"/> without an expected return (what Sniplake
    /// produces a document for). A <see cref="DocumentStatus.Done"/> document is the stage before: complete, waiting to go out,
    /// so neither finished nor in progress. Not the same as <see cref="IsClosed(Document)"/>; an obsolete one is neither either.
    /// </summary>
    public static bool IsFinished(Document document) => IsFinished(Get(document), GetExpectReturn(document));

    /// <inheritdoc cref="IsFinished(Document)"/>
    public static bool IsFinished(DocumentStatus status, bool expectReturn) =>
        status == DocumentStatus.Out && !expectReturn;

    /// <summary>
    /// True when the document still needs work or a result: <see cref="DocumentStatus.Draft"/>, <see cref="DocumentStatus.Editing"/>
    /// or <see cref="DocumentStatus.Out"/> with an expected return.
    /// </summary>
    public static bool IsInProgress(Document document) => IsInProgress(Get(document), GetExpectReturn(document));

    /// <inheritdoc cref="IsInProgress(Document)"/>
    public static bool IsInProgress(DocumentStatus status, bool expectReturn) =>
        status is DocumentStatus.Draft or DocumentStatus.Editing || (status == DocumentStatus.Out && expectReturn);

    /// <summary>
    /// Whether a set of documents (those lying directly in a folder) is finished: at least one went out for good and none is in
    /// progress. Done and obsolete documents are ignored; an empty set is not finished.
    /// </summary>
    public static bool IsFinished(IEnumerable<Document> documents)
    {
        var anyFinished = false;
        foreach (var document in documents)
        {
            if (IsInProgress(document))
            {
                return false;
            }

            anyFinished |= IsFinished(document);
        }

        return anyFinished;
    }

    /// <summary>
    /// Sets the status. <see cref="DocumentStatus.Draft"/> removes the field (a document without it is a draft). For
    /// <see cref="DocumentStatus.Out"/> a given <paramref name="handOff"/> replaces the hand-off fields and without one
    /// they are kept; any other status removes them.
    /// </summary>
    public static void Set(Document document, DocumentStatus status, HandOff? handOff = null)
    {
        if (status == DocumentStatus.Draft)
        {
            Clear(document);
            return;
        }

        var previous = Get(document);
        Put(document, FieldName, Key(status));

        if (status != DocumentStatus.Out)
        {
            RemoveOutFields(document);
        }
        else if (handOff is not null)
        {
            WriteHandOff(document, handOff);
        }
        else if (previous != DocumentStatus.Out)
        {
            RemoveOutFields(document); // a leftover from an earlier hand-off is not carried into a new one
        }
    }

    /// <summary>Replaces the hand-off of a document that is already <see cref="DocumentStatus.Out"/>.</summary>
    public static void SetHandOff(Document document, HandOff handOff)
    {
        if (Get(document) != DocumentStatus.Out)
        {
            throw new InvalidOperationException("Only an out document can say where it went.");
        }

        WriteHandOff(document, handOff);
    }

    /// <summary>Removes all status fields (the document becomes a draft); for a document that leaves the projects.</summary>
    public static void Clear(Document document)
    {
        document.Fields.Remove(FieldName);
        RemoveOutFields(document);
    }

    /// <summary>
    /// How many whole days a <see cref="DocumentStatus.Draft"/> or <see cref="DocumentStatus.Editing"/> document has gone
    /// without a change, if that is at least <paramref name="thresholdDays"/>; otherwise (and always for
    /// <see cref="DocumentStatus.Done"/>, <see cref="DocumentStatus.Out"/> and <see cref="DocumentStatus.Obsolete"/>) null. Not a status, only a calculation.
    /// </summary>
    public static int? StaleDays(Document document, DateTime now, int thresholdDays)
    {
        if (thresholdDays <= 0 || Get(document) is DocumentStatus.Done or DocumentStatus.Out or DocumentStatus.Obsolete)
        {
            return null;
        }

        var changed = document.Updated ?? document.Created;
        if (changed is null)
        {
            return null;
        }

        var days = (int)Math.Floor((now - changed.Value).TotalDays);
        return days >= thresholdDays ? days : null;
    }

    private static string? GetOutText(Document document, string field) =>
        Get(document) == DocumentStatus.Out
        && document.Fields.TryGetValue(field, out var raw)
        && raw?.ToString()?.Trim() is { Length: > 0 } text
            ? text
            : null;

    private static void WriteHandOff(Document document, HandOff handOff)
    {
        PutOrRemove(document, OutForFieldName, Clean(handOff.For));
        PutOrRemove(document, OutToFieldName, Clean(handOff.To));
        PutOrRemove(document, OutReturnFieldName, handOff.ExpectReturn ? true : null);
    }

    private static void RemoveOutFields(Document document)
    {
        document.Fields.Remove(OutForFieldName);
        document.Fields.Remove(OutToFieldName);
        document.Fields.Remove(OutReturnFieldName);
    }

    private static string? Clean(string? text)
    {
        var trimmed = text?.ReplaceLineEndings(" ").Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }
        return trimmed.Length <= MaxOutTextLength ? trimmed : trimmed[..MaxOutTextLength];
    }

    private static void PutOrRemove(Document document, string name, object? value)
    {
        if (value is null)
        {
            document.Fields.Remove(name);
        }
        else
        {
            Put(document, name, value);
        }
    }

    // An existing field keeps its place; a new one goes after the closest status field before it that exists, else first.
    private static void Put(Document document, string name, object value)
    {
        if (document.Fields.ContainsKey(name))
        {
            document.Fields[name] = value;
            return;
        }

        var at = 0;
        for (var i = Array.IndexOf(Order, name) - 1; i >= 0; i--)
        {
            if (document.Fields.ContainsKey(Order[i]))
            {
                at = document.Fields.IndexOf(Order[i]) + 1;
                break;
            }
        }
        document.Fields.Insert(at, name, value);
    }
}

