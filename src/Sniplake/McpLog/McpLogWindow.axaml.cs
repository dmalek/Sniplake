using Avalonia.Controls;
using Sniplake.ViewModels.McpLog;

namespace Sniplake.McpLog;

/// <summary>The request log in a window of its own. It follows the log while it is open and stops when it is closed.</summary>
public partial class McpLogWindow : Window
{
    public McpLogWindow()
        : this(null!)
    {
    }

    public McpLogWindow(McpLogViewModel log)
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
