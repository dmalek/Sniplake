using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Sniplake.Core.Localization;
using Sniplake.ViewModels;
using Sniplake.ViewModels.Dialogs;
using Sniplake.ViewModels.ImportLog;

namespace Sniplake.ImportLog;

/// <summary>Opens the import log in one <see cref="ImportLogWindow"/> that is not modal; a second request brings it to the front.</summary>
public sealed class ImportLogWindowService(WorkspaceContext workspace, IDialogService dialogs) : IImportLogWindowService
{
    private ImportLogWindow? _window;

    public Action? ShowInMainWindow { get; set; }

    public void Show()
    {
        if (_window is { } open)
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }

            open.Activate();
            return;
        }

        var log = new ImportLogViewModel(workspace, dialogs, MoveToMainWindow, Loc.T("importLog.showInMain"));
        var window = new ImportLogWindow(log);
        window.Closed += (_, _) => _window = null;
        _window = window;
        window.Show(); // no owner: it lives on its own, beside the main window, and does not follow it when that is minimized
    }

    private void MoveToMainWindow()
    {
        _window?.Close();
        ShowInMainWindow?.Invoke();
        if ((Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow is { } main)
        {
            if (main.WindowState == WindowState.Minimized)
            {
                main.WindowState = WindowState.Normal;
            }

            main.Activate();
        }
    }
}
