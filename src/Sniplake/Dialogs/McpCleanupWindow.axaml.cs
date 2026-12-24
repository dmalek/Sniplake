using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.ViewModels.McpCleanup;

namespace Sniplake.Dialogs;

/// <summary>Tools: tidies the copies of documents and the request log the MCP server leaves next to settings.json.</summary>
public partial class McpCleanupWindow : Window
{
    public McpCleanupWindow() => InitializeComponent();

    public McpCleanupWindow(McpCleanupViewModel model) : this() => DataContext = model;

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
