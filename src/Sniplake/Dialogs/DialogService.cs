using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Sniplake.Core.Localization;
using Sniplake.Core.Models;
using Sniplake.Core.Storage;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.Documents;
using Sniplake.ViewModels.Folders;
using Sniplake.ViewModels.Projects;

namespace Sniplake.Dialogs;

/// <summary>
/// The questions of the view models as small modal windows over the main window. Built in code: each is a message or a field
/// with OK and Cancel, so a XAML file for each would only be noise.
/// </summary>
public sealed class DialogService : IDialogService
{
    private readonly Func<Window?> _owner;

    public DialogService(Func<Window?> owner) => _owner = owner;

    public async Task<string?> PromptAsync(string title, string prompt, string initialText = "")
    {
        var box = new TextBox { Text = initialText, MinWidth = 320 };
        box.AttachedToVisualTree += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return await ShowAsync<string?>(title, window =>
        {
            void Accept() => window.Close(box.Text);
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Accept();
                    e.Handled = true;
                }
            };
            return Layout(new TextBlock { Text = prompt, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap }, box, Buttons(window, Accept, acceptLabel: Loc.T("common.ok"), cancelResult: null));
        });
    }

    public async Task<bool> ConfirmAsync(string title, string message) =>
        await ShowAsync<bool?>(title, window =>
            Layout(new TextBlock { Text = message, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, MaxWidth = 420 }, null,
                Buttons(window, () => window.Close(true), acceptLabel: Loc.T("common.ok"), cancelResult: false))) == true;

    public async Task<FolderDestination?> ChooseDestinationAsync(DestinationPickerViewModel picker) =>
        _owner() is { } owner ? await new DestinationPickerWindow(picker).ShowDialog<FolderDestination?>(owner) : null;

    public async Task<NewItemAnswer?> AskNewItemAsync(NewItemViewModel item) =>
        _owner() is { } owner ? await new NewItemWindow(item).ShowDialog<NewItemAnswer?>(owner) : null;

    public async Task ShowInfoAsync(string title, string message) =>
        await ShowAsync<bool?>(title, window =>
            Layout(new TextBlock { Text = message, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, MaxWidth = 420 }, null,
                Buttons(window, () => window.Close(true), acceptLabel: Loc.T("common.ok"), cancelResult: true, showCancel: false)));

    public async Task<string?> PickFolderAsync(string title)
    {
        if (_owner() is not { } owner)
        {
            return null;
        }

        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new global::Avalonia.Platform.Storage.FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count == 1 ? folders[0].Path.LocalPath : null;
    }

    public async Task<bool?> ConfirmOrCancelAsync(string title, string message) =>
        await ShowAsync<ThreeWay?>(title, window =>
        {
            var yes = new Button { Content = Loc.T("common.yes"), IsDefault = true, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
            yes.Click += (_, _) => window.Close(ThreeWay.Yes);
            var no = new Button { Content = Loc.T("common.no"), MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
            no.Click += (_, _) => window.Close(ThreeWay.No);
            var cancel = new Button { Content = Loc.T("common.cancel"), MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
            cancel.Click += (_, _) => window.Close(ThreeWay.Cancel);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { yes, no, cancel } };
            return Layout(new TextBlock { Text = message, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, MaxWidth = 420 }, null, row);
        }) switch
        {
            ThreeWay.Yes => true,
            ThreeWay.No => false,
            _ => null, // Cancel, Escape or no window to ask in
        };

    private enum ThreeWay
    {
        Yes,
        No,
        Cancel,
    }

    public async Task<ProjectInfo?> EditProjectAsync(ProjectInfo initial, bool isNew) =>
        _owner() is { } owner
            ? await new ProjectPropertiesWindow(new ProjectPropertiesViewModel(initial, isNew)).ShowDialog<ProjectInfo?>(owner)
            : null;

    public async Task<bool> EditSettingsAsync(Sniplake.ViewModels.Settings.SettingsViewModel settings)
    {
        if (_owner() is not { } owner)
        {
            return false;
        }

        var saved = await new SettingsWindow(settings).ShowDialog<bool>(owner);
        if (saved)
        {
            ThemeApplier.Apply(settings.Theme); // the language is applied after a restart
            Sniplake.Preview.MarkdownPreview.DocumentTheme = settings.PreviewTheme;
        }

        return saved;
    }

    public async Task ShowWorkspacesAsync(Sniplake.ViewModels.Workspaces.WorkspacesViewModel workspaces)
    {
        if (_owner() is { } owner)
        {
            await new WorkspacesWindow(workspaces).ShowDialog(owner);
        }
    }

    public async Task<Sniplake.ViewModels.Workspaces.WorkspaceEditResult?> EditWorkspaceAsync(Sniplake.ViewModels.Workspaces.WorkspaceEditViewModel workspace) =>
        _owner() is { } owner
            ? await new WorkspaceEditWindow(workspace).ShowDialog<Sniplake.ViewModels.Workspaces.WorkspaceEditResult?>(owner)
            : null;

    public async Task<Sniplake.Core.Settings.UserProfile?> EditProfileAsync(UserProfileViewModel profile) =>
        _owner() is { } owner
            ? await new UserProfileWindow(profile).ShowDialog<Sniplake.Core.Settings.UserProfile?>(owner)
            : null;

    public async Task<HandOffAnswer?> AskHandOffAsync(HandOffViewModel handOff) =>
        _owner() is { } owner ? await new HandOffWindow(handOff).ShowDialog<HandOffAnswer?>(owner) : null;

    public async Task<bool> AskMaintenanceAsync(MaintenanceViewModel maintenance) =>
        _owner() is { } owner && await new MaintenanceWindow(maintenance).ShowDialog<bool>(owner);

    public async Task<ExportTarget?> AskExportAsync(ExportViewModel export) =>
        _owner() is { } owner ? await new ExportWindow(export).ShowDialog<ExportTarget?>(owner) : null;

    public async Task<KindAppearanceEdit?> EditKindAsync(DocumentKind kind, ProjectInfo info, string kindName) =>
        _owner() is { } owner
            ? await new KindPropertiesWindow(new KindPropertiesViewModel(kind, info, kindName)).ShowDialog<KindAppearanceEdit?>(owner)
            : null;

    public async Task<FolderInfo?> EditFolderAsync(string folderName, FolderInfo info) =>
        _owner() is { } owner
            ? await new FolderPropertiesWindow(new FolderPropertiesViewModel(folderName, info)).ShowDialog<FolderInfo?>(owner)
            : null;

    public async Task<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?> ChooseStatusMovesAsync(
        IReadOnlyList<StatusInUse> affected, IReadOnlyList<DocumentStatus> targets)
    {
        if (_owner() is not { } owner)
        {
            return null;
        }

        var title = Loc.T("project.statusMoveTitle");
        var boxes = new Dictionary<DocumentStatus, ComboBox>();
        var rows = new StackPanel { Spacing = 8 };
        foreach (var (status, count) in affected)
        {
            var box = new ComboBox { Width = 220 };
            foreach (var target in targets)
            {
                box.Items.Add(new StatusMoveChoice(Loc.F("project.statusMoveTo", DocumentStatusField.Label(target)), target));
            }

            box.Items.Add(new StatusMoveChoice(Loc.T("project.statusMoveDelete"), null));
            box.SelectedIndex = 0;
            boxes[status] = box;

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(new TextBlock
            {
                Text = Loc.F("project.statusMoveRow", DocumentStatusField.Label(status), count),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 12, 0),
            });
            Grid.SetColumn(box, 1);
            row.Children.Add(box);
            rows.Children.Add(row);
        }

        var window = new Window
        {
            Title = title,
            Width = 560,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            CanMinimize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };
        var ok = new Button { Content = Loc.T("common.ok"), IsDefault = true, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += async (_, _) =>
        {
            var moves = boxes.ToDictionary(p => p.Key, p => ((StatusMoveChoice)p.Value.SelectedItem!).Target);
            var deleting = moves.Where(m => m.Value is null).Select(m => m.Key).ToList();
            // Deleting is for good (or into the bin): the person confirms it once more before anything is changed.
            if (deleting.Count > 0
                && !await ConfirmAsync(title, Loc.F("project.statusMoveDeleteAsk", string.Join(", ", deleting.Select(DocumentStatusField.Label)))))
            {
                return;
            }

            window.Close(moves);
        };
        var cancel = new Button { Content = Loc.T("common.cancel"), MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center, IsCancel = true };
        cancel.Click += (_, _) => window.Close(null);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, ok } };
        window.Content = Layout(
            new TextBlock { Text = Loc.T("project.statusMoveIntro"), TextWrapping = global::Avalonia.Media.TextWrapping.Wrap }, rows, buttons);
        return await window.ShowDialog<IReadOnlyDictionary<DocumentStatus, DocumentStatus?>?>(owner);
    }

    /// <summary>An entry of the list of what to do with the documents of a status being turned off: a status to move them to, or null to delete them.</summary>
    private sealed record StatusMoveChoice(string Text, DocumentStatus? Target)
    {
        public override string ToString() => Text;
    }

    private static async Task CopyAsync(Avalonia.Input.Platform.IClipboard clipboard, string text)
    {
        var data = new Avalonia.Input.DataTransfer();
        data.Add(Avalonia.Input.DataTransferItem.CreateText(text));
        await clipboard.SetDataAsync(data);
    }

    /// <summary>Puts the text on the clipboard of the main window.</summary>
    public async Task CopyToClipboardAsync(string text)
    {
        if (_owner()?.Clipboard is { } clipboard)
        {
            await CopyAsync(clipboard, text);
        }
    }

    /// <summary>The prompt of an action: read-only text with "Copy" (stays open, says "Copied"), "Copy and close" and "OK".</summary>
    public async Task ShowCopyTextAsync(string title, string description, string text)
    {
        if (_owner() is not { } owner)
        {
            return;
        }

        var window = new Window
        {
            Title = title,
            Width = 560,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            CanMinimize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };
        var box = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
            MinHeight = 100,
            MaxHeight = 240,
        };
        Avalonia.Automation.AutomationProperties.SetName(box, title);
        var copy = new Button { Content = Loc.T("common.copy"), MinWidth = 96, HorizontalContentAlignment = HorizontalAlignment.Center };
        copy.Click += async (_, _) =>
        {
            if (window.Clipboard is { } clipboard)
            {
                await CopyAsync(clipboard, text);
                copy.Content = Loc.T("share.copied");
            }
        };
        var copyClose = new Button { Content = Loc.T("actions.dialog.copyClose"), IsDefault = true, MinWidth = 96, HorizontalContentAlignment = HorizontalAlignment.Center };
        copyClose.Classes.Add("accent");
        copyClose.Click += async (_, _) =>
        {
            if (window.Clipboard is { } clipboard)
            {
                await CopyAsync(clipboard, text);
            }

            window.Close();
        };
        var ok = new Button { Content = Loc.T("common.ok"), IsCancel = true, MinWidth = 96, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => window.Close();
        var buttons = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(copy, Dock.Left);
        DockPanel.SetDock(ok, Dock.Right);
        DockPanel.SetDock(copyClose, Dock.Right);
        copyClose.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(copy);
        buttons.Children.Add(ok);
        buttons.Children.Add(copyClose);
        window.Content = Layout(new TextBlock { Text = description, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap }, box, buttons);
        await window.ShowDialog(owner);
    }

    public async Task ShowErrorAsync(string message) =>
        await ShowAsync<bool?>("Sniplake", window =>
            Layout(new TextBlock { Text = message, TextWrapping = global::Avalonia.Media.TextWrapping.Wrap, MaxWidth = 420 }, null,
                Buttons(window, () => window.Close(true), acceptLabel: Loc.T("common.ok"), cancelResult: true, showCancel: false)));

    private async Task<T?> ShowAsync<T>(string title, Func<Window, Control> content)
    {
        var window = new Window
        {
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            CanMinimize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };
        window.Content = content(window);
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                window.Close(default(T));
            }
        };

        return _owner() is { } owner ? await window.ShowDialog<T?>(owner) : default;
    }

    private static Control Layout(Control message, Control? field, Control buttons)
    {
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(20) };
        panel.Children.Add(message);
        if (field is not null)
        {
            panel.Children.Add(field);
        }

        panel.Children.Add(buttons);
        return panel;
    }

    private static Control Buttons(Window window, Action onAccept, string acceptLabel, object? cancelResult, bool showCancel = true)
    {
        var ok = new Button { Content = acceptLabel, IsDefault = true, MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Click += (_, _) => onAccept();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        if (showCancel)
        {
            var cancel = new Button { Content = Loc.T("common.cancel"), MinWidth = 80, HorizontalContentAlignment = HorizontalAlignment.Center };
            cancel.Click += (_, _) => window.Close(cancelResult);
            row.Children.Add(cancel);
        }

        row.Children.Add(ok);
        return row;
    }
}
