using Avalonia.Controls;
using Sniplake.ViewModels.ImportLog;

namespace Sniplake.ImportLog;

/// <summary>The import log in a window of its own. It follows the log while it is open and stops when it is closed.</summary>
public partial class ImportLogWindow : Window
{
    public ImportLogWindow()
        : this(null!)
    {
    }

    public ImportLogWindow(ImportLogViewModel log)
    {
        InitializeComponent();
        DataContext = log;
        if (log is not null)
        {
            log.IsActive = true;
            Closed += (_, _) =>
            {
                log.IsActive = false;
                log.Dispose();
            };
        }
    }
}
