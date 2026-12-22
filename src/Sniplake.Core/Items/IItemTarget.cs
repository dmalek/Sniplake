using Sniplake.Core.Search;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Items;

/// <summary>
/// The place new items are created in: one project, with the services that work on it. The MCP server
/// and the application each put it together their own way; <see cref="ItemCreator"/> only needs this much.
/// </summary>
public interface IItemTarget
{
    /// <summary>Name of the project the items go to; null when there is no project.</summary>
    string? Project { get; }

    FolderPathResolver Resolver { get; }

    ITemplateService Templates { get; }

    IDocumentRepository Repository { get; }

    DocumentIndex Index { get; }

    /// <summary>The properties of the project (its document kinds, statuses); null when there is no project.</summary>
    Task<ProjectInfo?> ReadProjectInfoAsync(CancellationToken cancellationToken = default);

    /// <summary>The key (path relative to <c>projects/</c>) under which the default template of a folder is stored.</summary>
    string TemplateKey(string folder);
}
