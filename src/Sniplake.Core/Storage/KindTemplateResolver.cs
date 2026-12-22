using Sniplake.Core.Models;

namespace Sniplake.Core.Storage;

/// <summary>Works out which template a new document gets from its kind: the kind's own template when it has one, else the folder's default.</summary>
public static class KindTemplateResolver
{
    /// <summary>
    /// The template of <paramref name="kind"/> (its file in <c>templates/</c>, when the kind has a built-in template and the file is
    /// there); otherwise the default template of <paramref name="templateKey"/> (the folder).
    /// </summary>
    public static async Task<DocumentTemplate> ResolveAsync(
        ITemplateService templates, DocumentKind? kind, string templateKey, CancellationToken cancellationToken = default)
    {
        if (kind is { } wanted && DocumentKinds.HasTemplate(wanted))
        {
            var file = DocumentKinds.TemplateFileName(wanted);
            var all = (await templates.ListAsync(cancellationToken)).Templates;
            if (all.FirstOrDefault(t => t.FileName.Equals(file, StringComparison.OrdinalIgnoreCase)) is { } own)
            {
                return own;
            }
        }

        return await templates.GetForFolderAsync(templateKey, cancellationToken);
    }
}
