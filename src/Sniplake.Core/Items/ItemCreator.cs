using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Core.Items;

/// <summary>What to create. The destination folder is already resolved and exists (it is never created here).</summary>
public sealed class ItemDraft
{
    public required string Title { get; init; }

    public required string Content { get; init; }

    /// <summary>Folder inside the documents folder (inside the project for a project); empty is the top level of the project.</summary>
    public required string Folder { get; init; }

    /// <summary>The kind of a project document; null for none.</summary>
    public DocumentKind? Kind { get; init; }

    /// <summary>Template by name or file name; null for the template of the kind (if it has one), else the default of the folder.</summary>
    public string? Template { get; init; }

    /// <summary>true: the content is the whole body; false or null: it goes to the template's content place (or after the template).</summary>
    public bool? Complete { get; init; }

    /// <summary>Extra tags; the <see cref="AccessTag"/> among them is dropped.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>The tag that marks what an assistant wrote (put first); null when the item is not marked.</summary>
    public string? AccessTag { get; init; }

    /// <summary>MCP writes links to documents with spaces as %20; imported files are kept exactly as they are.</summary>
    public bool EncodeLinkSpaces { get; init; } = true;

    public int MaxContentChars { get; init; } = ItemInput.MaxContentChars;
}

/// <summary>The saved item and the name of the template it was made from.</summary>
public sealed record CreatedItem(Document Document, string TemplateName, ProjectInfo? ProjectInfo);

/// <summary>
/// Creates one new item: the rules that apply whoever asks (an assistant over MCP, an import from a file). It checks the
/// text, tags and fields, refuses secrets, makes the item from a template, gives a project document its first status,
/// and saves it; an existing item is never replaced (the repository numbers a taken file name).
/// </summary>
public static class ItemCreator
{
    public static async Task<CreatedItem> CreateAsync(IItemTarget target, ItemDraft draft, CancellationToken cancellationToken = default)
    {
        var title = ItemInput.ValidateTitle(draft.Title);
        ItemInput.ValidateText(draft.Content, startsTheDocument: true, draft.MaxContentChars);
        var content = draft.EncodeLinkSpaces ? ItemInput.EncodeLinkSpaces(draft.Content) : draft.Content;
        var extraTags = ItemInput.ValidateTags(draft.Tags)
            .Where(t => draft.AccessTag is null || !string.Equals(t, draft.AccessTag, StringComparison.CurrentCultureIgnoreCase))
            .ToList();

        if (SecretCheck.Check(title, content, string.Join('\n', extraTags)) is { } secret)
        {
            throw new ItemRejectedException(ItemRejection.SecretFound, secret);
        }

        var info = await target.ReadProjectInfoAsync(cancellationToken);
        var template = await LoadTemplateAsync(target, draft.Template, draft.Folder, cancellationToken, draft.Kind);

        if (draft.Complete is null && template.IsStructured() && !HasContentPlace(template))
        {
            // Without this the text would land under the template's empty headings, which then appear twice.
            throw new ItemRejectedException(
                ItemRejection.TemplateNeedsComplete,
                $"The template '{template.Name}' is structured and has no {{{{content}}}} place. Nothing was saved. "
                + "Write the whole document following its headings and set complete=true "
                + "(complete=false only appends the text after the empty template).");
        }

        Document document;
        if (draft.Complete == true)
        {
            // The text is the whole body: the template only gives the fields (and the placeholders in the text are filled in).
            var whole = new DocumentTemplate
            {
                FileName = template.FileName,
                Name = template.Name,
                Fields = template.Fields,
                Content = content.TrimEnd() + "\n",
            };
            document = target.Templates.CreateDocument(whole, title, draft.Folder);
        }
        else
        {
            document = target.Templates.CreateDocument(WithContentPlace(template), title, draft.Folder, content);
        }

        ProjectStatuses.ApplyDefault(document, info); // the first status the project uses (Draft unless the user turned it off)
        if (draft.Kind is { } kind)
        {
            DocumentKindField.Set(document, kind);
        }

        foreach (var name in (draft.AccessTag is null ? [] : new[] { draft.AccessTag }).Concat(extraTags))
        {
            if (!document.Tags.Contains(name, StringComparer.CurrentCultureIgnoreCase))
            {
                document.Tags.Add(name);
            }
        }

        // SaveAsync gives a new document a free file name (numbered if taken), so an existing document is never replaced.
        try
        {
            await target.Repository.SaveAsync(document, cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The message of such an exception names the file with its full path, which must never be shown.
            throw new ItemRejectedException(ItemRejection.FileAccess, "The item could not be saved (file access problem). Nothing was saved.");
        }
        target.Index.Update(document);

        return new CreatedItem(document, template.Name, info);
    }

    public static bool HasContentPlace(DocumentTemplate template) =>
        template.Content.Contains("{{content}}", StringComparison.Ordinal);

    private static DocumentTemplate WithContentPlace(DocumentTemplate template)
    {
        if (HasContentPlace(template))
        {
            return template;
        }

        // A template without {{content}} keeps its structure; the text is added after its body so that nothing is lost.
        return new DocumentTemplate
        {
            FileName = template.FileName,
            Name = template.Name,
            Fields = template.Fields,
            Content = template.Content.TrimEnd() + "\n\n{{content}}\n",
        };
    }

    /// <summary>The template by name (or file name); else the template of the kind (when it has one and it is in <c>templates/</c>); else the default one of the folder.</summary>
    public static async Task<DocumentTemplate> LoadTemplateAsync(
        IItemTarget target, string? requested, string folder, CancellationToken cancellationToken = default, DocumentKind? kind = null)
    {
        if (string.IsNullOrWhiteSpace(requested))
        {
            return await KindTemplateResolver.ResolveAsync(target.Templates, kind, target.TemplateKey(folder), cancellationToken);
        }

        return await FindNamedTemplateAsync(target.Templates, requested, cancellationToken);
    }

    /// <summary>A template by name or file name. Templates live in the workspace, so no project is needed.</summary>
    public static async Task<DocumentTemplate> FindNamedTemplateAsync(
        ITemplateService templates, string requested, CancellationToken cancellationToken = default)
    {
        var all = (await templates.ListAsync(cancellationToken)).Templates;
        var wanted = requested.Trim();
        return all.FirstOrDefault(t => t.Name.Equals(wanted, StringComparison.CurrentCultureIgnoreCase))
               ?? all.FirstOrDefault(t => t.FileName.Equals(wanted, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(t => Path.GetFileNameWithoutExtension(t.FileName).Equals(wanted, StringComparison.OrdinalIgnoreCase))
               ?? throw new ItemRejectedException(
                   ItemRejection.TemplateNotFound,
                   $"There is no template '{wanted}'. Available: {string.Join(", ", all.Select(t => t.Name))}. Ask the user which one to use.");
    }
}
