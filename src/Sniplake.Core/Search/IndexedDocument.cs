using Sniplake.Core.Models;

namespace Sniplake.Core.Search;

/// <summary>A document together with pre-normalized text, so searching does not repeat that work.</summary>
public sealed class IndexedDocument
{
    private IndexedDocument(Document document)
    {
        Document = document;
        Title = SearchTextNormalizer.Normalize(document.Title);
        Folder = SearchTextNormalizer.Normalize(document.FolderPath);
        Content = SearchTextNormalizer.Normalize(document.Content);
        Tags = document.Tags.Select(SearchTextNormalizer.Normalize).ToArray();
        Status = DocumentStatusField.Get(document);
        IsClosed = DocumentStatusField.IsClosed(document);
    }

    public Document Document { get; }

    internal string Title { get; }

    internal string Folder { get; }

    internal string Content { get; }

    internal IReadOnlyList<string> Tags { get; }

    /// <summary>The status of a project document; <see cref="DocumentStatus.Draft"/> for everything else.</summary>
    internal DocumentStatus Status { get; }

    /// <summary>A obsolete document, or an out one that is not expected back: hidden unless a status is asked for.</summary>
    internal bool IsClosed { get; }

    /// <summary>Snapshot of the document's current state; call again after the document was changed.</summary>
    public static IndexedDocument Create(Document document) => new(document);
}
