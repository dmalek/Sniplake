using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Settings;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Workspaces;

namespace Sniplake.ViewModels.Onboarding;

/// <summary>One choice in a list of the welcome dialog; its label follows the language when that is switched.</summary>
public sealed class WelcomeChoice<T> : ObservableObject
{
    private readonly Func<string> _label;

    public WelcomeChoice(T value, Func<string> label)
    {
        Value = value;
        _label = label;
    }

    public T Value { get; }

    public string Label => _label();

    public void Refresh() => OnPropertyChanged(nameof(Label));

    public override string ToString() => Label;
}

/// <summary>
/// The welcome dialog of the first run: three steps (your choices, how Sniplake works, connecting an AI tool). It only collects
/// the answers; <see cref="Apply"/> writes them into the settings. The language is switched at once, so the dialog and everything
/// built after it already speak it.
/// </summary>
public sealed partial class WelcomeViewModel : ObservableObject
{
    public const int StepCount = 4;

    private readonly string _serverPath;
    private readonly Action<AppTheme>? _themeChanged;
    private readonly List<Action> _refreshers = [];
    private readonly AppSettings _settings;
    private Workspace? _workspace;

    public WelcomeViewModel(
        AppSettings settings, string serverPath, string defaultFolder, IDialogService dialogs, Action<AppTheme>? themeChanged = null)
    {
        _settings = settings;
        DefaultFolder = defaultFolder;
        NewWorkspace = new WorkspaceEditViewModel(settings, null, WorkspaceEditMode.New, dialogs) { Name = "Sniplake" };
        ExistingWorkspace = new WorkspaceEditViewModel(settings, null, WorkspaceEditMode.OpenExisting, dialogs);
        _serverPath = serverPath;
        _themeChanged = themeChanged;

        Languages = [.. Loc.Languages.Select(l => new WelcomeChoice<string>(l.Code, () => l.NativeName))];
        Themes =
        [
            Choice(AppTheme.System, "settings.themeSystem"),
            Choice(AppTheme.Light, "settings.themeLight"),
            Choice(AppTheme.Dark, "settings.themeDark"),
        ];
        OpenModes =
        [
            Choice(DocumentOpenMode.NotSet, "settings.modeNotSet"),
            Choice(DocumentOpenMode.Edit, "settings.modeEdit"),
            Choice(DocumentOpenMode.BlockEdit, "settings.modeBlockEdit"),
            Choice(DocumentOpenMode.Preview, "settings.modePreview"),
        ];
        Clients =
        [
            new WelcomeChoice<McpClient>(McpClient.ClaudeDesktop, () => Loc.T("aiConfig.claudeDesktop")),
            new WelcomeChoice<McpClient>(McpClient.ClaudeCode, () => Loc.T("aiConfig.claudeCode")),
            new WelcomeChoice<McpClient>(McpClient.VsCode, () => Loc.T("aiConfig.vsCode")),
            new WelcomeChoice<McpClient>(McpClient.Codex, () => Loc.T("aiConfig.codex")),
        ];
        _refreshers.Add(() => Clients.ToList().ForEach(c => c.Refresh()));

        _selectedLanguage = Languages.FirstOrDefault(l => l.Value == Loc.Normalize(settings.Language)) ?? Languages[0];
        _selectedTheme = Themes.First(t => t.Value == settings.Theme);
        _selectedOpenMode = OpenModes.First(m => m.Value == settings.DocumentOpenMode);
        _selectedClient = Clients[0];
        _name = settings.Profile.Name;
    }

    private WelcomeChoice<T> Choice<T>(T value, string key)
    {
        var choice = new WelcomeChoice<T>(value, () => Loc.T(key));
        _refreshers.Add(choice.Refresh);
        return choice;
    }

    /// <summary>Where the default workspace is made (shown to the person).</summary>
    public string DefaultFolder { get; }

    /// <summary>The fields of "create my own workspace" (name and location).</summary>
    public WorkspaceEditViewModel NewWorkspace { get; }

    /// <summary>The fields of "connect an existing workspace" (a folder that already is one).</summary>
    public WorkspaceEditViewModel ExistingWorkspace { get; }

    public ObservableCollection<WelcomeChoice<string>> Languages { get; }

    public ObservableCollection<WelcomeChoice<AppTheme>> Themes { get; }

    public ObservableCollection<WelcomeChoice<DocumentOpenMode>> OpenModes { get; }

    public ObservableCollection<WelcomeChoice<McpClient>> Clients { get; }

    [ObservableProperty]
    private WelcomeChoice<string> _selectedLanguage;

    [ObservableProperty]
    private WelcomeChoice<AppTheme> _selectedTheme;

    [ObservableProperty]
    private WelcomeChoice<DocumentOpenMode> _selectedOpenMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfigText), nameof(ConfigFileText))]
    private WelcomeChoice<McpClient> _selectedClient;

    [ObservableProperty]
    private string _name;

    /// <summary>Whether the example project is created (on by default).</summary>
    [ObservableProperty]
    private bool _createSampleProject = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStepChoices), nameof(IsStepWorkspace), nameof(IsStepHow), nameof(IsStepAi), nameof(CanGoBack), nameof(IsLastStep), nameof(StepText), nameof(StepTitle))]
    private int _step;

    public bool IsStepChoices => Step == 0;

    public bool IsStepWorkspace => Step == 1;

    public bool IsStepHow => Step == 2;

    public bool IsStepAi => Step == 3;

    /// <summary>Which workspace the person wants: the default one (nothing to set up), their own, or an existing one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorkspaceNew), nameof(CanCreateSample))]
    private bool _isWorkspaceDefault = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCreateSample))]
    private bool _isWorkspaceNew;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCreateSample))]
    private bool _isWorkspaceExisting;

    /// <summary>An existing workspace has its own documents, so the example project is only offered for a new one.</summary>
    public bool CanCreateSample => !IsWorkspaceExisting;

    /// <summary>Whether the example project is to be made: asked for and not an existing workspace.</summary>
    public bool WantsSampleProject => Finished && CreateSampleProject && CanCreateSample;

    /// <summary>Why the workspace could not be prepared; shown on the workspace step.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWorkspaceError))]
    private string _workspaceError = string.Empty;

    public bool HasWorkspaceError => WorkspaceError.Length > 0;

    public bool CanGoBack => Step > 0;

    public bool IsLastStep => Step == StepCount - 1;

    /// <summary>True when the person finished (rather than skipped or closed the dialog).</summary>
    public bool Finished { get; private set; }

    public string ConfigText => McpClientConfig.Build(SelectedClient.Value, _serverPath);

    public string ConfigFileText => Loc.F("aiConfig.file", McpClientConfig.TargetFile(SelectedClient.Value));

    partial void OnSelectedLanguageChanged(WelcomeChoice<string> value)
    {
        Loc.Initialize(value.Value);
        foreach (var refresh in _refreshers)
        {
            refresh();
        }

        OnPropertyChanged(string.Empty); // every text of the dialog is read again
    }

    partial void OnSelectedThemeChanged(WelcomeChoice<AppTheme> value) => _themeChanged?.Invoke(value.Value);

    public string Title => Loc.T("welcome.title");

    public string StepText => Loc.F("welcome.step", Step + 1, StepCount);

    public string StepTitle => Loc.T(Step switch { 0 => "welcome.step1.title", 1 => "welcome.ws.title", 2 => "welcome.step2.title", _ => "welcome.step3.title" });

    public string Step1Intro => Loc.T("welcome.step1.intro");

    public string LanguageLabel => Loc.T("settings.language");

    public string ThemeLabel => Loc.T("settings.theme");

    public string NameLabel => Loc.T("welcome.name");

    public string NameHint => Loc.T("welcome.nameHint");

    public string OpenModeLabel => Loc.T("welcome.openMode");

    public string WorkspaceIntro => Loc.T("welcome.ws.intro");

    public string WorkspaceDefaultLabel => Loc.T("welcome.ws.default");

    public string WorkspaceDefaultHint => Loc.F("welcome.ws.defaultHint", DefaultFolder);

    public string WorkspaceNewLabel => Loc.T("welcome.ws.new");

    public string WorkspaceNewHint => Loc.T("welcome.ws.newHint");

    public string WorkspaceExistingLabel => Loc.T("welcome.ws.existing");

    public string WorkspaceExistingHint => Loc.T("welcome.ws.existingHint");

    public string Step2Intro => Loc.T("welcome.step2.intro");

    public string Step2Body => Loc.T("welcome.step2.body");

    public string SampleLabel => Loc.F("welcome.sample", Core.Onboarding.SampleProjectContent.Load().Name);

    public string SampleHint => Loc.T("welcome.sampleHint");

    public string Step3Intro => Loc.T("welcome.step3.intro");

    public string Step3How => Loc.T("welcome.step3.how");

    public string CopyLabel => Loc.T("common.copy");

    public string BackLabel => Loc.T("welcome.back");

    public string NextLabel => Loc.T("welcome.next");

    public string FinishLabel => Loc.T("welcome.finish");

    public string SkipLabel => Loc.T("welcome.skip");

    [RelayCommand]
    private void Back()
    {
        if (Step > 0)
        {
            Step--;
        }
    }

    /// <summary>
    /// Moves to the next step; on the last one it finishes. Leaving the workspace step checks what was entered, and finishing
    /// prepares the workspace folder; a problem keeps the dialog (or brings it back) on the workspace step with the reason shown.
    /// Returns true when the dialog is finished.
    /// </summary>
    public async Task<bool> NextAsync()
    {
        WorkspaceError = string.Empty;
        if (Step == 1 && ChosenEdit() is { } edit && edit.TryBuild() is null)
        {
            return false; // the edit dialog model shows what is wrong
        }

        if (Step < StepCount - 1)
        {
            Step++;
            return false;
        }

        if (ChosenEdit() is { } chosen)
        {
            var mode = chosen.Mode;
            var result = chosen.TryBuild();
            if (result is null)
            {
                Step = 1;
                return false;
            }

            try
            {
                _workspace = await WorkspaceSetup.PrepareAsync(_settings, mode, result);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                WorkspaceError = Loc.F("workspaces.createFailed", result.Path, ex.Message);
                Step = 1;
                return false;
            }
        }

        Finished = true;
        return true;
    }

    /// <summary>The fields of the chosen workspace kind, or null for the default workspace.</summary>
    private WorkspaceEditViewModel? ChosenEdit() => IsWorkspaceNew ? NewWorkspace : IsWorkspaceExisting ? ExistingWorkspace : null;

    /// <summary>Writes the answers into the settings (a skipped dialog keeps only the language and theme already chosen).</summary>
    public void Apply(AppSettings settings)
    {
        settings.Language = Loc.Normalize(SelectedLanguage.Value);
        settings.Theme = SelectedTheme.Value;
        if (!Finished)
        {
            return;
        }

        settings.DocumentOpenMode = SelectedOpenMode.Value;
        if (_workspace is { } workspace)
        {
            settings.Workspaces.Add(workspace);
            WorkspaceCatalog.Activate(settings, workspace.Name);
        }

        var name = Name.Trim();
        if (name != settings.Profile.Name)
        {
            settings.Profile = new UserProfile { Id = Guid.NewGuid(), Name = name, Email = settings.Profile.Email };
        }
    }
}
