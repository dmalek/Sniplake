using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Actions;
using Sniplake.Core.Localization;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Editor;
using Sniplake.ViewModels.Layout;
using Sniplake.ViewModels.Navigation;

namespace Sniplake.ViewModels.ActionsPage;

/// <summary>An action in the list: its path in the actions folder and the title it is shown under.</summary>
public sealed record ActionRow(string Path, string Title);

/// <summary>
/// The Actions page: the actions of the workspace on the left, the text of the chosen one on the right, where it is edited
/// as text (header and body). Making, renaming and deleting go through the action service, which also keeps the rules . It takes the place of the folders, the list and the editor while
/// the Actions section is chosen.
/// </summary>
public sealed partial class ActionsPaneViewModel : PaneViewModel
{
    public const string PaneId = "actions";

    private readonly WorkspaceContext _workspace;
    private readonly NavigationPaneViewModel _navigation;
    private readonly IDialogService _dialogs;
    private readonly IReadOnlyList<PaneViewModel> _hiddenWhileShown;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private bool _isActive;
    private bool _changingSelection;

    public ActionsPaneViewModel(
        WorkspaceContext workspace, NavigationPaneViewModel navigation, IReadOnlyList<PaneViewModel> hiddenWhileShown, IDialogService dialogs)
        : base(PaneId, Loc.T("actions.menu"), order: 6, width: null, minWidth: 560)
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
                SetActive(_navigation.SelectedSection == MainSection.Actions);
            }
        };
    }

    public string TitleLabel { get; } = Loc.T("actions.menu");
    public string NewLabel { get; } = Loc.T("actions.new");
    public string AddDefaultLabel { get; } = Loc.T("actions.addDefault");
    public string AddDefaultNoneLabel { get; } = Loc.T("actions.addDefaultNone");
    public string RenameLabel { get; } = Loc.T("common.rename");
    public string DeleteLabel { get; } = Loc.T("common.delete");
    public string SaveLabel { get; } = Loc.T("common.save");
    public string HintText { get; } = Loc.T("actions.pageHint");
    public string EmptyText { get; } = Loc.T("actions.empty");
    public string PickText { get; } = Loc.T("actions.pick");
    public string UnsavedLabel { get; } = Loc.T("editor.unsaved");

    public ObservableCollection<ActionRow> Actions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    private bool _hasActions;

    public bool ShowEmpty => !HasActions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(ShowPick))]
    private ActionRow? _selected;

    public bool HasSelection => Selected is not null;

    public bool ShowPick => Selected is null;

    /// <summary>The editor shared with the documents; it holds the text of the chosen one.</summary>
    public PageTextEditor Editor { get; }

    /// <summary>The text of the chosen action (header and body); changing it makes it unsaved until <see cref="SaveCommand"/>.</summary>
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

    /// <summary>The actions that could not be read, one line each; empty when all could.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadErrors))]
    private string _loadErrors = string.Empty;

    public bool HasLoadErrors => LoadErrors.Length > 0;

    partial void OnSelectedChanged(ActionRow? value)
    {
        if (!_changingSelection)
        {
            _ = SelectAsync(value);
        }
    }

    /// <summary>Reads the list of actions (and the chosen one again).</summary>
    public async Task LoadAsync(string? select = null)
    {
        if (_workspace.Current is not { } session)
        {
            return;
        }

        var keep = select ?? Selected?.Path;
        var result = await session.Actions.ListAsync();
        _changingSelection = true;
        try
        {
            Actions.Clear();
            foreach (var action in result.Actions)
            {
                Actions.Add(new ActionRow(action.RelativePath, action.Title));
            }

            HasActions = Actions.Count > 0;
            LoadErrors = string.Join("\n", result.Errors.Select(e => e.RelativePath + ": " + e.Message));
            Selected = Actions.FirstOrDefault(t => string.Equals(t.Path, keep, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _changingSelection = false;
        }

        await ReadSelectedAsync();
    }

    private async Task SelectAsync(ActionRow? value)
    {
        // Asked before the chosen one is replaced: with unsaved changes the person may keep working on this action.
        if (IsDirty && !await _dialogs.ConfirmAsync(Loc.T("content.unsavedTitle"), Loc.T("actions.discardBody")))
        {
            _changingSelection = true;
            try
            {
                Selected = Actions.FirstOrDefault(t => t.Path == _previousPath);
            }
            finally
            {
                _changingSelection = false;
            }

            return;
        }

        await ReadSelectedAsync();
    }

    private string? _previousPath;

    private async Task ReadSelectedAsync()
    {
        _previousPath = Selected?.Path;
        var text = Selected is { } row && _workspace.Current is { } session
            ? await session.Actions.ReadTextAsync(row.Path) ?? string.Empty
            : string.Empty;
        if (Selected is null)
        {
            _header = string.Empty;
            Editor.Close();
        }
        else
        {
            // Only the text under the header is edited; a header that cannot be read is shown with the text, to be put right.
            var valid = _workspace.Current?.Actions.Validate(text) is null;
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

        await session.Actions.SaveTextAsync(row.Path, _header + Text);
        await LoadAsync(row.Path);
    });

    private bool CanSave() => Selected is not null && IsDirty;

    [RelayCommand]
    private Task NewAsync() => RunAsync(async session =>
    {
        if (!await CanLeaveAsync()
            || await _dialogs.PromptAsync(Loc.T("actions.new"), Loc.T("common.name")) is not { } entered
            || entered.Trim() is not { Length: > 0 } name)
        {
            return;
        }

        await LoadAsync(await session.Actions.CreateAsync(name));
    });

    /// <summary>
    /// The built-in actions (in the UI language) that are not in the actions folder now, i.e. those the person may add again;
    /// an action counts as present when one with the same title is there.
    /// </summary>
    public async Task<IReadOnlyList<DefaultAction>> MissingDefaultsAsync()
    {
        if (_workspace.Current is not { } session)
        {
            return [];
        }

        var present = (await session.Actions.ListAsync()).Actions
            .Select(a => a.Title)
            .ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        return DefaultActions.All().Where(a => !present.Contains(a.Title)).ToList();
    }

    /// <summary>Writes a built-in action to the actions folder and chooses it.</summary>
    public Task AddDefaultAsync(DefaultAction action) => RunAsync(async session =>
    {
        if (!await CanLeaveAsync())
        {
            return;
        }

        await LoadAsync(await session.Actions.AddDefaultAsync(action));
    });

    [RelayCommand]
    private Task RenameAsync() => RunAsync(async session =>
    {
        if (Selected is not { } row || !await CanLeaveAsync()
            || await _dialogs.PromptAsync(Loc.T("actions.rename"), Loc.T("actions.newName"), row.Title) is not { } entered
            || entered.Trim() is not { Length: > 0 } name || name == row.Title)
        {
            return;
        }

        await LoadAsync(await session.Actions.RenameAsync(row.Path, name));
    });

    [RelayCommand]
    private Task DeleteAsync() => RunAsync(async session =>
    {
        if (Selected is not { } row
            || !await _dialogs.ConfirmAsync(Loc.T("actions.deleteTitle"), Loc.F("actions.deleteBody", row.Title)))
        {
            return;
        }

        await session.Actions.DeleteAsync(row.Path);
        Editor.AcceptText(); // what was typed goes with the action
        await LoadAsync(string.Empty);
    });

    /// <summary>With unsaved changes the person decides first whether they may be lost (new and rename reload the list).</summary>
    private async Task<bool> CanLeaveAsync() =>
        !IsDirty || await _dialogs.ConfirmAsync(Loc.T("content.unsavedTitle"), Loc.T("actions.discardBody"));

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
