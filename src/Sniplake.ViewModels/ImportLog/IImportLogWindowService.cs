namespace Sniplake.ViewModels.ImportLog;

/// <summary>
/// The import log in a window of its own, which stays open beside the main window while the person works. The view project
/// implements it; there is only one such window, a second request brings it to the front.
/// </summary>
public interface IImportLogWindowService
{
    /// <summary>What happens when the person moves the log from the window into the main window (the layout shows the page).</summary>
    Action? ShowInMainWindow { get; set; }

    /// <summary>Opens the window, or brings it to the front when it is open.</summary>
    void Show();
}

/// <summary>Used where no windows are wired (tests, design time): nothing opens.</summary>
public sealed class NoImportLogWindow : IImportLogWindowService
{
    public Action? ShowInMainWindow { get; set; }

    public void Show()
    {
    }
}
