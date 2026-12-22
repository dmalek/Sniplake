using System.Diagnostics;
using Sniplake.ViewModels.Editor;

namespace Sniplake.Editor;

/// <summary>Opens a file in the app the system has for it and shows it in File Explorer (Windows).</summary>
public sealed class ShellFileLauncher : IFileLauncher
{
    public bool Open(string path) => Start(new ProcessStartInfo(path) { UseShellExecute = true });

    public bool OpenUri(string uri) => Start(new ProcessStartInfo(uri) { UseShellExecute = true });

    public bool Reveal(string path) =>
        Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { "/select," + path }, UseShellExecute = false });

    private static bool Start(ProcessStartInfo info)
    {
        try
        {
            using var process = Process.Start(info);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return false;
        }
    }
}
