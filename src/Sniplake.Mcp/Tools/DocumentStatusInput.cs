using ModelContextProtocol;
using Sniplake.Core.Models;

namespace Sniplake.Mcp.Tools;

/// <summary>Reads the status filter of a search; the assistant never writes a status, only the user does.</summary>
public static class DocumentStatusInput
{
    /// <summary>The five values, as they are written to the assistant in descriptions and errors.</summary>
    public const string Values = "draft, editing, done, out, obsolete";

    /// <summary>Null when nothing was given; otherwise one of the five statuses.</summary>
    public static DocumentStatus? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        return DocumentStatusField.TryParse(text, out var status)
            ? status
            : throw new McpException($"status must be one of: {Values}.");
    }

    /// <summary>The statuses to search for; empty for any.</summary>
    public static List<DocumentStatus> ParseList(IEnumerable<string>? texts) =>
        (texts ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => Parse(t)!.Value).Distinct().ToList();

    /// <summary>The hand-off of an out document for the answer; null for any other document.</summary>
    public static object? HandOffOutput(Document document) =>
        DocumentStatusField.GetHandOff(document) is { } h ? new { @for = h.For, to = h.To, expectReturn = h.ExpectReturn } : null;
}
