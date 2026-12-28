using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Sniplake.Core.Localization;
using Sniplake.Core.Settings;

namespace Sniplake.Dialogs;

/// <summary>Tools: the connection text for an AI tool (Claude Desktop, Claude Code, VS Code, Codex) on the left the tool, on the right the text to copy.</summary>
public partial class AiConfigWindow : Window
{
    private sealed record ToolEntry(McpClient Client, string Name)
    {
        public override string ToString() => Name;
    }

    private readonly string _serverPath = FindServerPath();

    public AiConfigWindow()
    {
        InitializeComponent();
        Title = Loc.T("aiConfig.title");
        this.FindControl<TextBlock>("HintText")!.Text = Loc.T("aiConfig.hint");
        this.FindControl<Button>("CopyButton")!.Content = Loc.T("common.copy");
        this.FindControl<Button>("CloseButton")!.Content = Loc.T("common.close");

        var list = this.FindControl<ListBox>("ToolList")!;
        list.ItemsSource = new[]
        {
            new ToolEntry(McpClient.ClaudeDesktop, Loc.T("aiConfig.claudeDesktop")),
            new ToolEntry(McpClient.ClaudeCode, Loc.T("aiConfig.claudeCode")),
            new ToolEntry(McpClient.VsCode, Loc.T("aiConfig.vsCode")),
            new ToolEntry(McpClient.Codex, Loc.T("aiConfig.codex")),
        };
        list.SelectedIndex = 0;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    /// <summary>The MCP server sits in the "mcp" folder next to the app.</summary>
    internal static string FindServerPath()
    {
        var name = OperatingSystem.IsWindows() ? "sniplake-mcp.exe" : "sniplake-mcp";
        return Path.Combine(AppContext.BaseDirectory, "mcp", name);
    }

    private void ToolList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (this.FindControl<ListBox>("ToolList")!.SelectedItem is not ToolEntry entry)
        {
            return;
        }

        this.FindControl<TextBox>("ConfigBox")!.Text = McpClientConfig.Build(entry.Client, _serverPath);
        this.FindControl<TextBlock>("FileText")!.Text = Loc.F("aiConfig.file", McpClientConfig.TargetFile(entry.Client));
        this.FindControl<Button>("CopyButton")!.Content = Loc.T("common.copy");
    }

    private async void Copy_Click(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is not { } clipboard)
        {
            return;
        }

        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(this.FindControl<TextBox>("ConfigBox")!.Text ?? string.Empty));
        await clipboard.SetDataAsync(data);
        this.FindControl<Button>("CopyButton")!.Content = Loc.T("share.copied");
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
