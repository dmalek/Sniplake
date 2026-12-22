namespace Sniplake.Core.Sharing;

/// <summary>A document shared on the local network; the random <see cref="Token"/> is the only thing that opens it.</summary>
public sealed class ShareLink
{
    public string Token { get; set; } = string.Empty;

    /// <summary>Name of the workspace the document lives in.</summary>
    public string Workspace { get; set; } = string.Empty;

    /// <summary>Path of the document relative to the root folder of the documents, '/' separators.</summary>
    public string DocumentPath { get; set; } = string.Empty;

    /// <summary>Title when the link was made or last opened; only for the list of shared documents.</summary>
    public string Title { get; set; } = string.Empty;

    public DateTime CreatedUtc { get; set; }

    /// <summary>Null: never expires.</summary>
    public DateTime? ExpiresUtc { get; set; }

    public DateTime? LastOpenedUtc { get; set; }

    public bool IsExpired(DateTime nowUtc) => ExpiresUtc is { } expires && expires <= nowUtc;
}
