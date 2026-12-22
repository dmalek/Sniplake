using Sniplake.Core.Localization;
using Sniplake.Core.Models;

namespace Sniplake.Core.Actions;

/// <summary>The two prompt templates: <c>{0}</c> the action, <c>{1}</c> the document(s), <c>{2}</c> the project. The instructions are not in the prompt: the assistant reads the action itself (<c>get_action</c>).</summary>
public sealed record ActionPromptTexts(string OneDocument, string ManyDocuments)
{
    public static ActionPromptTexts Current => new(Loc.T("actions.prompt.one"), Loc.T("actions.prompt.many"));
}

/// <summary>Builds the text the user pastes into an AI chat to apply an action to project documents.</summary>
public static class ActionPromptBuilder
{
    public static string Build(string promptName, IReadOnlyList<string> documentPaths, string project) =>
        Build(promptName, documentPaths, project, ActionPromptTexts.Current);

    public static string Build(
        string promptName, IReadOnlyList<string> documentPaths, string project, ActionPromptTexts texts)
    {
        if (documentPaths.Count == 0)
        {
            throw new ArgumentException("At least one document is needed.", nameof(documentPaths));
        }

        var template = documentPaths.Count == 1 ? texts.OneDocument : texts.ManyDocuments;
        var documents = string.Join(", ", documentPaths.Select(Quote));
        return string.Format(System.Globalization.CultureInfo.CurrentCulture, template, Quote(promptName), documents, Quote(project));
    }

    /// <summary>
    /// How the prompt names documents: by title, like the user sees them. A title that several documents of the project share
    /// is given with its folder inside the project (<c>Plans/Review</c>), so the assistant can tell them apart.
    /// </summary>
    public static IReadOnlyList<string> DocumentNames(IEnumerable<Document> selected, IEnumerable<Document> projectDocuments)
    {
        var all = projectDocuments.ToList();
        return [.. selected.Select(document =>
        {
            var project = ProjectOf(document);
            var shared = all.Count(d => ProjectOf(d).Equals(project, StringComparison.OrdinalIgnoreCase)
                                        && d.Title.Equals(document.Title, StringComparison.CurrentCultureIgnoreCase)) > 1;
            return shared ? FolderInProject(document) + document.Title : document.Title;
        })];
    }

    private static string FolderInProject(Document document)
    {
        var folders = document.FolderPath.Split('/', StringSplitOptions.RemoveEmptyEntries).Skip(1);
        var path = string.Join('/', folders);
        return path.Length == 0 ? string.Empty : path + "/";
    }

    /// <summary>The project of a document: the first folder of its path.</summary>
    public static string ProjectOf(Document document) =>
        document.FolderPath.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;

    private static string Quote(string text) => "\"" + text.Replace("\"", "\\\"") + "\"";
}
