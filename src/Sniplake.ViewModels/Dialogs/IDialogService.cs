using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Projects;

namespace Sniplake.ViewModels.Dialogs;

/// <summary>A status being turned off in a project and how many documents still have it.</summary>
public sealed record StatusInUse(DocumentStatus Status, int Count);

/// <summary>
/// The questions the view models ask the person. The view project implements it with real dialogs; the tests with a script of
/// answers. Every method returns the "no" answer (null or false) when the person cancels.
/// </summary>
public interface IDialogService
{
    /// <summary>Asks for a line of text (a name or a title); null when cancelled.</summary>
    Task<string?> PromptAsync(string title, string prompt, string initialText = "");

    /// <summary>Asks to confirm something; true only when the person agrees.</summary>
    Task<bool> ConfirmAsync(string title, string message);

    /// <summary>Shows the destination picker (already initialised) and returns the folder chosen, or null when cancelled.</summary>
    Task<FolderDestination?> ChooseDestinationAsync(DestinationPickerViewModel picker);

    /// <summary>Shows the dialog for a new document (already initialised); null when cancelled.</summary>
    Task<NewItemAnswer?> AskNewItemAsync(NewItemViewModel item);

    /// <summary>Tells the person something that is not an error.</summary>
    Task ShowInfoAsync(string title, string message);

    /// <summary>Asks a question with three answers: true (yes), false (no) or null (cancel, which stops what was being done).</summary>
    Task<bool?> ConfirmOrCancelAsync(string title, string message);

    /// <summary>
    /// Shows the project properties (<paramref name="isNew"/>: a project being created); returns the properties entered, or null when cancelled.
    /// </summary>
    Task<ProjectInfo?> EditProjectAsync(ProjectInfo initial, bool isNew);

    /// <summary>Asks for an existing folder on the computer; null when the person cancels.</summary>
    Task<string?> PickFolderAsync(string title);

    /// <summary>
    /// Shows the properties of a document kind in a project (description, icon and colour); returns what was chosen, or null when
    /// cancelled. <paramref name="kindName"/> is the name shown (read only).
    /// </summary>
    Task<KindAppearanceEdit?> EditKindAsync(DocumentKind kind, ProjectInfo info, string kindName);

    /// <summary>
    /// Shows the properties of a folder inside a project (name, description, icon and colour); returns what was entered, or null when
    /// cancelled. <paramref name="folderName"/> is the name of the folder on disk.
    /// </summary>
    Task<FolderInfo?> EditFolderAsync(string folderName, FolderInfo info) => Task.FromResult<FolderInfo?>(null);

    /// <summary>
    /// Asks what happens to the documents that still have a status being turned off: for each status, the status to move them to
    /// (one of <paramref name="targets"/>) or null to delete them; null as a whole when cancelled.
    /// </summary>
    Task<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?> ChooseStatusMovesAsync(
        IReadOnlyList<StatusInUse> affected, IReadOnlyList<DocumentStatus> targets);

    /// <summary>Shows the application settings; true when they were saved.</summary>
    Task<bool> EditSettingsAsync(Settings.SettingsViewModel settings);

    /// <summary>Shows the list of workspaces (loaded by the caller) until it is closed.</summary>
    Task ShowWorkspacesAsync(Workspaces.WorkspacesViewModel workspaces) => Task.CompletedTask;

    /// <summary>Shows the dialog of one workspace; what was entered, or null when cancelled.</summary>
    Task<Workspaces.WorkspaceEditResult?> EditWorkspaceAsync(Workspaces.WorkspaceEditViewModel workspace) =>
        Task.FromResult<Workspaces.WorkspaceEditResult?>(null);

    /// <summary>Shows the hand-off dialog of a document that goes out; what was entered, or null when cancelled.</summary>
    Task<HandOffAnswer?> AskHandOffAsync(HandOffViewModel handOff) => Task.FromResult<HandOffAnswer?>(null);

    /// <summary>Shows the export dialog (format and folder); what was chosen, or null when cancelled.</summary>
    Task<Core.Storage.ExportTarget?> AskExportAsync(ExportViewModel export) => Task.FromResult<Core.Storage.ExportTarget?>(null);

    /// <summary>Shows the profile of the user (name and email); the profile entered, or null when cancelled.</summary>
    Task<Core.Settings.UserProfile?> EditProfileAsync(UserProfileViewModel profile) => Task.FromResult<Core.Settings.UserProfile?>(null);

    /// <summary>Shows the maintenance dialog of a project (rows already filled); true when the person pressed Clean up. The ticks are read from <paramref name="maintenance"/>.</summary>
    Task<bool> AskMaintenanceAsync(Projects.MaintenanceViewModel maintenance) => Task.FromResult(false);

    /// <summary>Shows a read-only text the person copies elsewhere (the prompt of an action), with buttons to copy it.</summary>
    Task ShowCopyTextAsync(string title, string description, string text) => Task.CompletedTask;

    /// <summary>Puts the text on the system clipboard.</summary>
    Task CopyToClipboardAsync(string text) => Task.CompletedTask;

    /// <summary>Tells the person that something went wrong.</summary>
    Task ShowErrorAsync(string message);
}

/// <summary>Used where no dialogs are wired (design time, tests that do not ask anything): every question is answered with "no".</summary>
public sealed class NoDialogs : IDialogService
{
    public Task<string?> PromptAsync(string title, string prompt, string initialText = "") => Task.FromResult<string?>(null);

    public Task<bool> ConfirmAsync(string title, string message) => Task.FromResult(false);

    public Task<FolderDestination?> ChooseDestinationAsync(DestinationPickerViewModel picker) =>
        Task.FromResult<FolderDestination?>(null);

    public Task ShowInfoAsync(string title, string message) => Task.CompletedTask;

    public Task<NewItemAnswer?> AskNewItemAsync(NewItemViewModel item) => Task.FromResult<NewItemAnswer?>(null);

    public Task<bool?> ConfirmOrCancelAsync(string title, string message) => Task.FromResult<bool?>(null);

    public Task<ProjectInfo?> EditProjectAsync(ProjectInfo initial, bool isNew) => Task.FromResult<ProjectInfo?>(null);

    public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);

    public Task<KindAppearanceEdit?> EditKindAsync(DocumentKind kind, ProjectInfo info, string kindName) =>
        Task.FromResult<KindAppearanceEdit?>(null);

    public Task<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?> ChooseStatusMovesAsync(
        IReadOnlyList<StatusInUse> affected, IReadOnlyList<DocumentStatus> targets) =>
        Task.FromResult<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?>(null);

    public Task<bool> EditSettingsAsync(Settings.SettingsViewModel settings) => Task.FromResult(false);

    public Task ShowErrorAsync(string message) => Task.CompletedTask;
}
