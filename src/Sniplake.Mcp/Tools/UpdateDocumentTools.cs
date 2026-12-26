using Sniplake.Core.Items;
using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;

namespace Sniplake.Mcp.Tools;

[McpServerToolType]
public sealed class UpdateDocumentTools
{
    private readonly McpContext _context;

    public UpdateDocumentTools(McpContext context)
    {
        _context = context;
    }

    /// <summary>The path as kept in the backups and the log: a project document is "projects/Project/path".</summary>
    internal static string LoggedPath(DocumentServices services, string relativePath) =>
        $"projects/{services.Project}/{relativePath}";

    // Documents end with a line break, as the ones Sniplake itself saves do.
    private static string WithFinalNewline(string text) => text.TrimEnd('\r', '\n') + "\n";

    private static readonly System.Text.RegularExpressions.Regex ListItem = new(@"^\s*(?:[-*+]|\d+[.)])\s", System.Text.RegularExpressions.RegexOptions.Compiled);

    // A blank line between paragraphs, but none when the text continues a list: a blank line would split it in two.
    private static string Separator(string existing, string addition)
    {
        var lastLine = existing.TrimEnd().Split('\n')[^1];
        var firstLine = addition.Split('\n')[0];
        return ListItem.IsMatch(lastLine) && ListItem.IsMatch(firstLine) ? "\n" : "\n\n";
    }

    /// <summary>A change to part of the text, like the Edit tool: <c>old</c> is replaced by <c>new</c>.</summary>
    public sealed class TextReplacement
    {
        [System.Text.Json.Serialization.JsonPropertyName("old")]
        [Description("Exact text to find, with its line breaks and indentation. Must occur exactly once unless all is true.")]
        public string? Old { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("new")]
        [Description("Text to put in its place (may be empty to delete).")]
        public string? New { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("all")]
        [Description("Replace every occurrence instead of requiring a single one.")]
        public bool All { get; set; }
    }

    /// <summary>Applies a replacement to the body; the text to find must be there, and once unless every occurrence is wanted.</summary>
    internal static string ApplyReplacement(string content, TextReplacement replace)
    {
        if (string.IsNullOrEmpty(replace.Old))
        {
            throw new McpException("replace.old must be the exact text to find.");
        }
        if (replace.New is null)
        {
            throw new McpException("replace.new is missing (use an empty string to delete the text).");
        }
        if (replace.Old == replace.New)
        {
            throw new McpException("replace.old and replace.new are the same, so nothing would change.");
        }

        var first = content.IndexOf(replace.Old, StringComparison.Ordinal);
        if (first < 0)
        {
            throw new McpException("replace.old was not found in the document. Read it again with get_document; the text must match exactly.");
        }
        if (!replace.All && content.IndexOf(replace.Old, first + replace.Old.Length, StringComparison.Ordinal) >= 0)
        {
            throw new McpException("replace.old occurs more than once. Include more of the surrounding text to make it unique, or set all to true.");
        }

        var newText = DocumentInput.EncodeLinkSpaces(replace.New);
        return replace.All
            ? content.Replace(replace.Old, newText, StringComparison.Ordinal)
            : string.Concat(content.AsSpan(0, first), newText, content.AsSpan(first + replace.Old.Length));
    }

    [McpServerTool(Name = "update_document", ReadOnly = false, Destructive = true, Idempotent = false)]
    [Description("Changes an existing document (a document of the focused project). Needs the user's permission in Sniplake settings and a document with the settings' tag (the ones create_document made have it). "
                 + "Text change, one of: replace {old, new} (like the Edit tool: smallest change, works on long documents, no version needed), append (add at the end), "
                 + "content (whole new text; needs the version from get_document; a copy of the old text is kept). Also: add tags. The status of a project document is never set here (only the user sets it, in Sniplake); only draft and editing documents can be changed, and a changed draft becomes working. "
                 + "When you have worked a [!TOAI] note into the text, remove the whole note (marker and text) in the same change. "
                 + "Title, folder, file name and the tag stay. Fails if the document changed after you read it (pass version to check). Secrets are refused.")]
    public async Task<string> UpdateDocument(
        [Description("Path as returned by search_documents.")] string path,
        [Description("The version from get_document. Required for content; checked when given with the other changes.")] string? version = null,
        [Description("The new text of the whole body. Not together with append or replace.")] string? content = null,
        [Description("Text to add at the end. Continues a list if the document ends with one and this starts with a list document. Not together with content or replace.")] string? append = null,
        [Description("Tags to add. Existing tags stay. The access tag from the user's settings is reserved and managed by the user: never add it (it is ignored if given).")] string[]? tags = null,
        [Description("Replace part of the text: {old, new, all?}. Not together with content or append.")] TextReplacement? replace = null,
        CancellationToken cancellationToken = default)
    {
        var session = await _context.OpenAsync(cancellationToken);
        var services = session.RequireProject();

        if (!session.Workspace.McpAllowEdit)
        {
            throw new McpException("Editing documents is switched off. The user can allow it in Sniplake settings (MCP server).");
        }
        var tag = session.WriteTag
                  ?? throw new McpException("Editing documents needs a tag, and none is set. The user can set it in Sniplake settings (MCP server).");

        var document = await DocumentAccess.LoadAsync(services, path, cancellationToken);
        if (!document.Tags.Contains(tag, StringComparer.CurrentCultureIgnoreCase))
        {
            throw new McpException(
                $"This document does not carry the tag '{tag}', so it may not be changed. The user can add that tag to the document in Sniplake to allow it.");
        }

        // A document the user has closed (done, handed off, obsolete) is theirs again: it can be changed only after they
        // set it back to editing or draft in Sniplake.
        if (DocumentStatusField.Get(document) is var status and not (DocumentStatus.Draft or DocumentStatus.Editing))
        {
            throw new McpException(
                $"This document is {DocumentStatusField.Key(status)}, so it may not be changed. The user can set it back to editing in Sniplake to allow it.");
        }

        var replacing = content is not null;
        var appending = append is not null;
        var patching = replace is not null;
        var extraTags = DocumentInput.ValidateTags(tags)
            .Where(t => !string.Equals(t, tag, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if ((replacing ? 1 : 0) + (appending ? 1 : 0) + (patching ? 1 : 0) > 1)
        {
            throw new McpException("Give only one of content (whole new text), append (add at the end) or replace (change part of the text), not both.");
        }
        if (!replacing && !appending && !patching && extraTags.Count == 0)
        {
            throw new McpException("There is nothing to change: give content, append, replace or tags.");
        }

        // The version is what get_document showed. If the document moved on since (the user edited it, or something else did),
        // the change was made without knowing that, so it is refused and the document must be read again.
        var current = ToolOutput.Version(services.Serializer.Serialize(document));
        if (replacing && string.IsNullOrWhiteSpace(version))
        {
            throw new McpException("Replacing the text needs the version of the document from get_document. Read the document first.");
        }
        if (!string.IsNullOrWhiteSpace(version) && !string.Equals(version.Trim(), current, StringComparison.OrdinalIgnoreCase))
        {
            throw new McpException("The document was changed after you read it, or the version is wrong. Read it again with get_document and redo the change.");
        }

        if (replacing)
        {
            // get_document cuts long documents; replacing one would delete the part that was never shown.
            if (document.Content.Length > ToolOutput.MaxContentChars)
            {
                throw new McpException("The document is longer than get_document shows, so its text cannot be replaced. Append to it instead.");
            }
            DocumentInput.ValidateText(content, startsTheDocument: true);
        }
        if (appending)
        {
            DocumentInput.ValidateText(append, startsTheDocument: false);
            if (document.Content.Length + append!.Length + 2 > DocumentInput.MaxContentChars)
            {
                throw new McpException($"The document would become too long (at most {DocumentInput.MaxContentChars} characters).");
            }
        }

        content = content is null ? null : DocumentInput.EncodeLinkSpaces(content);
        append = append is null ? null : DocumentInput.EncodeLinkSpaces(append);

        // The patch is applied to the text as it is now; a text that is too long to be shown still works, as the part to change was found by its content.
        string? patched = null;
        if (patching)
        {
            patched = ApplyReplacement(document.Content, replace!);
            if (string.IsNullOrWhiteSpace(patched))
            {
                throw new McpException("The document would be left without content.");
            }
            if (patched.Length > DocumentInput.MaxContentChars)
            {
                throw new McpException($"The document would become too long (at most {DocumentInput.MaxContentChars} characters).");
            }
            DocumentInput.ValidateText(patched, startsTheDocument: true);
        }

        if (SecretCheck.Check(content, append, replace?.New, string.Join('\n', extraTags)) is { } secret)
        {
            throw new McpException(secret);
        }

        var relativePath = document.RelativePath!;
        var loggedPath = LoggedPath(services, relativePath);
        if (replacing || patching)
        {
            // The old text must be safe somewhere before it goes; without a copy nothing is changed.
            try
            {
                _context.Backups.Save(session.WorkspaceId, loggedPath, services.Resolver.ResolveFile(relativePath));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new McpException("A safety copy of the document could not be made, so nothing was changed.");
            }
            document.Content = WithFinalNewline(patching ? patched! : content!);
        }
        else if (appending)
        {
            var addition = append!.Trim('\r', '\n');
            document.Content = WithFinalNewline(
                document.Content.Length == 0 ? addition : document.Content.TrimEnd() + Separator(document.Content, addition) + addition);
        }

        if (replacing || appending || patching)
        {
            if (DocumentStatusField.Get(document) == DocumentStatus.Draft)
            {
                DocumentStatusField.Set(document, DocumentStatus.Editing); // someone other than the user wrote in the draft
            }
        }

        var added = new List<string>();
        foreach (var name in extraTags)
        {
            if (!document.Tags.Contains(name, StringComparer.CurrentCultureIgnoreCase))
            {
                document.Tags.Add(name);
                added.Add(name);
            }
        }

        try
        {
            // Refuses if the file changed since it was loaded a moment ago; title, folder and the other header values are written back as they were.
            await services.Repository.SaveAsync(document, overwriteExternalChanges: false, cancellationToken: cancellationToken);
        }
        catch (DocumentConflictException)
        {
            throw new McpException("The document was changed in Sniplake while you were editing it. Read it again with get_document and redo the change.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The message of such an exception names the file with its full path, which the assistant must never see.
            throw new McpException("The document could not be saved (file access problem). Nothing was saved.");
        }

        services.Index.Update(document);
        _context.Audit.Write("update_document", session.WorkspaceName, loggedPath);

        // The version a later get_document will give, so the next change can follow without reading again.
        var saved = await services.Repository.LoadAsync(relativePath, cancellationToken) ?? document;
        return ToolOutput.Json(new
        {
            updated = true,
            path = relativePath,
            project = services.Project,
            version = ToolOutput.Version(services.Serializer.Serialize(saved)),
            changed = new[] { replacing || patching ? "text replaced" : appending ? "text appended" : null, added.Count > 0 ? "tags added" : null }
                .Where(c => c is not null),
            tags = saved.Tags,
            status = DocumentStatusField.Key(DocumentStatusField.Get(saved)),
        });
    }
}
