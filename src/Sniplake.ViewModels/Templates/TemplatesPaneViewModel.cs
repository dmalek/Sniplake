using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.Templates;

/// <summary>A template in the list: the name it is shown under and the file it is in.</summary>
public sealed record TemplateRow(string FileName, string Name);

/// <summary>
/// The Templates page: the templates of the workspace on the left, the text of the chosen one on the right, where it is edited
/// as text (header and body). Making, renaming and deleting go through the template service, which also keeps the rules (the default
/// template and the templates of document types cannot be deleted). It takes the place of the folders, the list and the editor while
/// the Templates section is chosen.
/// </summary>
public sealed partial class TemplatesPaneViewModel : PaneViewModel
{
    public const string PaneId = "templates";

    private readonly WorkspaceContext _workspace;
    private readonly NavigationPaneViewModel _navigation;
    private readonly IDialogService _dialogs;
    private readonly IReadOnlyList<PaneViewModel> _hiddenWhileShown;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private bool _isActive;
    private bool _changingSelection;

    public TemplatesPaneViewModel(
        WorkspaceContext workspace, NavigationPaneViewModel navigation, IReadOnlyList<PaneViewModel> hiddenWhileShown, IDialogService dialogs)
        : base(PaneId, Loc.T("common.templates"), order: 5, width: null, minWidth: 560)
    {
        _workspace = workspace;
        _navigation = navigation;
        _hiddenWhileShown = hiddenWhileShown;
        _dialogs = dialogs;
        IsVisible = false;
        Editor = new PageTextEditor(SaveFromEditorAsync);
        Editor.StateChanged += (_, _) => OnEditorChanged();

        _workspace.Changed += (_, _) => PostToUi(() =>
        {
            if (_isActive)
            {
                _ = LoadAsync();
            }
        });
        _navigation.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NavigationPaneViewModel.SelectedSection))
            {
                SetActive(_navigation.SelectedSection == MainSection.Templates);
            }
        };
    }

    public string TitleLabel { get; } = Loc.T("common.templates");
    public string NewLabel { get; } = Loc.T("main.newTemplate");
    public string RenameLabel { get; } = Loc.T("common.rename");
    public string DeleteLabel { get; } = Loc.T("common.delete");
    public string SaveLabel { get; } = Loc.T("common.save");
    public string EmptyText { get; } = Loc.T("main.emptyTemplates");
    public string PickText { get; } = Loc.T("templates.pick");
    public string UnsavedLabel { get; } = Loc.T("editor.unsaved");

    public ObservableCollection<TemplateRow> Templates { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    private bool _hasTemplates;

    public bool ShowEmpty => !HasTemplates;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(ShowPick))]
    private TemplateRow? _selected;

    public bool HasSelection => Selected is not null;

    public bool ShowPick => Selected is null;

    /// <summary>The editor shared with the documents; it holds the text of the chosen one.</summary>
    public PageTextEditor Editor { get; }

    /// <summary>The text of the chosen template (header and body); changing it makes it unsaved until <see cref="SaveCommand"/>.</summary>
    public string Text
    {
        get => Editor.Text;
        set => Editor.Text = value;
    }

    /// <summary>
    /// The header of the file (<c>---</c> block): not edited here, kept as it is and put in front of the text when it is saved.
    /// Empty when the file has none, or when its header is not valid (then the whole text is shown, so it can be put right).
    /// </summary>
    private string _header = string.Empty;

    public bool IsDirty => Selected is not null && Editor.IsDirty;

    private void OnEditorChanged()
    {
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(IsDirty));
        SaveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Ctrl+S in the editor: saves like the Save button and tells whether the text is saved now.</summary>
    private async Task<bool> SaveFromEditorAsync()
    {
        await SaveAsync();
        return !IsDirty;
    }

    /// <summary>The templates that could not be read, one line each; empty when all could.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadErrors))]
    private string _loadErrors = string.Empty;

    public bool HasLoadErrors => LoadErrors.Length > 0;

    partial void OnSelectedChanged(TemplateRow? value)
    {
        if (!_changingSelection)
        {
            _ = SelectAsync(value);
        }
    }

    /// <summary>Reads the list of templates (and the chosen one again).</summary>
    public async Task LoadAsync(string? select = null)
    {
        if (_workspace.Current is not { } session)
        {
            return;
        }

        var keep = select ?? Selected?.FileName;
        var result = await session.Templates.ListAsync();
        _changingSelection = true;
        try
        {
            Templates.Clear();
            foreach (var template in result.Templates)
            {
                Templates.Add(new TemplateRow(template.FileName, template.Name));
            }

            HasTemplates = Templates.Count > 0;
            LoadErrors = string.Join("\n", result.Errors.Select(e => e.RelativePath + ": " + e.Message));
            Selected = Templates.FirstOrDefault(t => string.Equals(t.FileName, keep, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _changingSelection = false;
        }

        await ReadSelectedAsync();
    }

    private async Task SelectAsync(TemplateRow? value)
    {
        // Asked before the chosen one is replaced: with unsaved changes the person may keep working on this template.
        if (IsDirty && !await _dialogs.ConfirmAsync(Loc.T("content.unsavedTitle"), Loc.T("templates.discardBody")))
        {
            _changingSelection = true;
            try
            {
                Selected = Templates.FirstOrDefault(t => t.FileName == _previousFileName);
            }
            finally
            {
                _changingSelection = false;
            }

            return;
        }

        await ReadSelectedAsync();
    }

    private string? _previousFileName;

    private async Task ReadSelectedAsync()
    {
        _previousFileName = Selected?.FileName;
        var text = Selected is { } row && _workspace.Current is { } session
            ? await session.Templates.ReadTextAsync(row.FileName) ?? string.Empty
            : string.Empty;
        if (Selected is null)
        {
            _header = string.Empty;
            Editor.Close();
        }
        else
        {
            // Only the text under the header is edited; a header that cannot be read is shown with the text, to be put right.
            var valid = _workspace.Current?.Templates.Validate(text) is null;
            var (header, body) = valid ? RawHeader.Split(text) : (string.Empty, text);
            _header = header;
            Editor.Open(body);
        }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => RunAsync(async session =>
    {
        if (Selected is not { } row)
        {
            return;
        }

        await session.Templates.SaveTextAsync(row.FileName, _header + Text);
        await LoadAsync(row.FileName);
    });

    private bool CanSave() => Selected is not null && IsDirty;

    [RelayCommand]
    private Task NewAsync() => RunAsync(async session =>
    {
        if (!await CanLeaveAsync()
            || await _dialogs.PromptAsync(Loc.T("main.newTemplate"), Loc.T("common.name")) is not { } entered
            || entered.Trim() is not { Length: > 0 } name)
        {
            return;
        }

        await LoadAsync(await session.Templates.CreateTemplateAsync(name));
    });

    [RelayCommand]
    private Task RenameAsync() => RunAsync(async session =>
    {
        if (Selected is not { } row || !await CanLeaveAsync()
            || await _dialogs.PromptAsync(Loc.T("main.renameTemplate"), Loc.T("main.newTemplateName"), row.Name) is not { } entered
            || entered.Trim() is not { Length: > 0 } name || name == row.Name)
        {
            return;
        }

        await session.Templates.RenameTemplateAsync(row.FileName, name);
        await LoadAsync(row.FileName);
    });

    [RelayCommand]
    private Task DeleteAsync() => RunAsync(async session =>
    {
        if (Selected is not { } row
            || !await _dialogs.ConfirmAsync(Loc.T("main.deleteTemplateTitle"), Loc.F("templates.deleteBody", row.Name)))
        {
            return;
        }

        await session.Templates.DeleteTemplateAsync(row.FileName);
        Editor.AcceptText(); // what was typed goes with the template
        await LoadAsync(string.Empty);
    });

    /// <summary>With unsaved changes the person decides first whether they may be lost (new and rename reload the list).</summary>
    private async Task<bool> CanLeaveAsync() =>
        !IsDirty || await _dialogs.ConfirmAsync(Loc.T("content.unsavedTitle"), Loc.T("templates.discardBody"));

    private async Task RunAsync(Func<WorkspaceSession, Task> action)
    {
        if (_workspace.Current is not { } session)
        {
            return;
        }

        try
        {
            await action(session);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
                                       or DocumentFormatException)
        {
            await _dialogs.ShowErrorAsync(ex.Message);
        }
    }

    private void SetActive(bool active)
    {
        if (active == _isActive)
        {
            return;
        }

        _isActive = active;
        if (active)
        {
            PageHiding.Hide(this, _hiddenWhileShown);

            IsVisible = true;
            _ = LoadAsync();
        }
        else
        {
            IsVisible = false;
            PageHiding.Restore(this, _hiddenWhileShown);
        }
    }

    private void PostToUi(Action action)
    {
        if (_ui is null || SynchronizationContext.Current == _ui)
        {
            action();
        }
        else
        {
            _ui.Post(_ => action(), null);
        }
    }
}
