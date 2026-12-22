using CommunityToolkit.Mvvm.ComponentModel;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Editor;

namespace Sniplake.ViewModels.Documents;

/// <summary>What the person entered for a new document; the kind is null for a document without one (the template follows from the kind).</summary>
public sealed record NewItemAnswer(string Title, DocumentKind? Kind, string Content);

/// <summary>
/// The dialog for a new document: where it goes (shown as text, the person is already in that folder), its title, its type
/// (right after the title) and the text. There is no template to choose: the type decides it. A template that is more than
/// a place for the text (headings, tasks) makes the first document from the template, so there is nothing to type here.
/// </summary>
public sealed partial class NewItemViewModel : ObservableObject
{
    private readonly WorkspaceSession _session;
    private readonly string _folderPath;
    private readonly DocumentKind? _preferredKind;
    private int _refresh;

    /// <param name="preferredKind">The type chosen in the "+" menu; it is chosen in the dialog when the project uses it.</param>
    public NewItemViewModel(WorkspaceSession session, string folderPath, string destinationText, string? error = null, DocumentKind? preferredKind = null)
    {
        _preferredKind = preferredKind;
        _session = session;
        _folderPath = folderPath;
        DestinationText = destinationText;
        ErrorMessage = error ?? string.Empty;
    }

    public string WindowTitle => Loc.T("main.newItem");

    public string DestinationText { get; }

    public string TitleLabel { get; } = Loc.T("common.title");

    public string KindLabel { get; } = Loc.T("kind.field");

    public string ContentLabel { get; } = Loc.T("save.documentContent");

    public string StructuredMessage { get; } = Loc.T("item.structuredMessage");

    public string ConfirmText { get; } = Loc.T("common.save");

    public string CancelText { get; } = Loc.T("common.cancel");

    [ObservableProperty]
    private string _errorMessage;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _content = string.Empty;

    /// <summary>The types the project uses, in the order of its settings (a single "none" choice when it uses none).</summary>
    [ObservableProperty]
    private IReadOnlyList<KindOption> _kinds = [];

    [ObservableProperty]
    private KindOption? _selectedKind;

    /// <summary>The template in use is more than a place for the text: the first document is made from it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowContentBox), nameof(ShowStructuredMessage))]
    private bool _templateStructured;

    public bool ShowContentBox => !TemplateStructured;

    public bool ShowStructuredMessage => TemplateStructured;

    partial void OnSelectedKindChanged(KindOption? value) => _ = RefreshStructuredAsync();

    public async Task InitializeAsync()
    {
        ProjectInfo? info = null;
        if (ProjectStatuses.ProjectOf(_folderPath) is { } project)
        {
            try
            {
                info = await _session.ProjectInfos.GetAsync(project);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // the dialog then offers no types
            }
        }

        var choices = KindOptionsOf(info).ToList();
        if (choices.Count == 0)
        {
            choices.Add(new KindOption(null, Loc.T("kind.none"), "folder", "#8A8A8A"));
        }

        Kinds = choices;
        SelectedKind = choices.FirstOrDefault(c => _preferredKind is not null && c.Kind == _preferredKind) ?? choices[0]; // else the first type of the project
        await RefreshStructuredAsync();
    }

    /// <summary>The types the project uses, in the order of its settings, with their labels, icons and colours (empty when it uses none).</summary>
    public static IReadOnlyList<KindOption> KindOptionsOf(ProjectInfo? info) =>
        ProjectKinds.Enabled(info).Select(kind =>
        {
            var label = ProjectKinds.SettingOf(info, kind)?.Label;
            return new KindOption(kind, string.IsNullOrWhiteSpace(label) ? Loc.T(DocumentKinds.LabelKey(kind)) : label,
                ProjectKinds.IconOf(info, kind), ProjectKinds.ColorOf(info, kind));
        }).ToList();

    /// <summary>Works out whether the template that would be used is structured: the one of the chosen type, else the folder's default.</summary>
    private async Task RefreshStructuredAsync()
    {
        var refresh = ++_refresh;
        try
        {
            var template = await KindTemplateResolver.ResolveAsync(_session.Templates, SelectedKind?.Kind, _folderPath);
            if (refresh == _refresh)
            {
                _effectiveTemplate = template;
                TemplateStructured = template.IsStructured() && !template.PutsContentInCodeBlock();
                UpdatePreview();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _effectiveTemplate = null;
            TemplateStructured = false;
            UpdatePreview();
        }
    }

    private DocumentTemplate? _effectiveTemplate;

    /// <summary>The first document the structured template makes (title and placeholders filled in), as Markdown for the preview.</summary>
    [ObservableProperty]
    private string _previewMarkdown = string.Empty;

    partial void OnTitleChanged(string value) => UpdatePreview();

    /// <summary>Fills in the template the way creating the document would, so the preview shows what will be made.</summary>
    private void UpdatePreview()
    {
        if (!TemplateStructured || _effectiveTemplate is not { } template)
        {
            PreviewMarkdown = string.Empty;
            return;
        }

        var title = Title.Trim().Length > 0 ? Title.Trim() : Loc.T("main.newDocument");
        try
        {
            PreviewMarkdown = _session.Templates.CreateDocument(template, title, _folderPath).Content;
        }
        catch (ArgumentException)
        {
            PreviewMarkdown = string.Empty;
        }
    }

    /// <summary>The answer; the text is left out when the template of the type makes the document.</summary>
    public NewItemAnswer Build() =>
        new(Title.Trim(), SelectedKind?.Kind, ShowContentBox ? Content : string.Empty);
}
