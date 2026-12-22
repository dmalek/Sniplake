using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Search;

namespace Sniplake.ViewModels.Search;

/// <summary>One line of the search results.</summary>
public sealed class SearchResultRow
{
    public SearchResultRow(AdvancedSearchResult hit)
    {
        Result = hit.Result;
        FoundInText = hit.MatchedIn == 0 ? string.Empty : Loc.F("search.foundIn", MatchedParts(hit.MatchedIn));

        var document = hit.Result.Document;
        if (document is null)
        {
            Title = string.Empty; // a hit without a document is not shown
            KindText = string.Empty;
            Location = string.Empty;
            DatesText = string.Empty;
            Snippet = string.Empty;
            return;
        }

        Title = document.Title;
        KindText = Loc.T("search.kindProject");
        Location = document.FolderPath;
        Snippet = hit.Snippet;
        TagTexts = [.. document.Tags];
        var status = DocumentStatusField.Get(document);
        StatusKey = DocumentStatusField.Key(status);
        StatusText = DocumentStatusField.Label(status);
        ShowReturnMark = status == DocumentStatus.Out && DocumentStatusField.GetExpectReturn(document);

        DatesText = string.Join("  ·  ", new[]
        {
            document.Updated is { } updated ? Loc.F("search.modified", updated.ToString("g")) : null,
            document.Created is { } created ? Loc.F("search.created", created.ToString("g")) : null,
        }.OfType<string>());
    }

    public SearchResult Result { get; }

    public string Title { get; }

    /// <summary>Where the result lies: the project.</summary>
    public string KindText { get; }

    public string Location { get; }

    /// <summary>The topic of a project document first, then the tags.</summary>
    public IReadOnlyList<string> TagTexts { get; } = [];

    /// <summary>Status of a project document (draft, editing, done, out, obsolete) for its coloured pill; empty for anything else.</summary>
    public string StatusKey { get; } = string.Empty;

    public string StatusText { get; } = string.Empty;

    public bool IsDraft => StatusKey == "draft";

    public bool IsEditing => StatusKey == "editing";

    public bool IsDone => StatusKey == "done";

    public bool IsOut => StatusKey == "out";

    public bool IsObsolete => StatusKey == "obsolete";

    /// <summary>An out document that is expected back: marked like in the list.</summary>
    public bool ShowReturnMark { get; }

    public string DatesText { get; }

    public string Snippet { get; }

    public string FoundInText { get; }

    public bool HasLocation => Location.Length > 0;

    /// <summary>Between the area and the folder; nothing when there is no folder.</summary>
    public string LocationSeparator => HasLocation ? "  ·  " : string.Empty;

    public bool HasTags => TagTexts.Count > 0;

    public bool HasStatus => StatusKey.Length > 0;

    public bool HasSnippet => Snippet.Length > 0;

    public bool HasFoundIn => FoundInText.Length > 0;

    private static string MatchedParts(SearchIn parts)
    {
        var names = new List<string>();
        if (parts.HasFlag(SearchIn.Title))
        {
            names.Add(Loc.T("search.in.title"));
        }

        if (parts.HasFlag(SearchIn.Tags))
        {
            names.Add(Loc.T("search.in.tags"));
        }

        if (parts.HasFlag(SearchIn.Folder))
        {
            names.Add(Loc.T("search.in.folder"));
        }

        if (parts.HasFlag(SearchIn.Content))
        {
            names.Add(Loc.T("search.in.content"));
        }

        return string.Join(", ", names);
    }

    public override string ToString() => Title;
}
