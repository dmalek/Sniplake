using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Controls;

namespace Sniplake.Preview;

/// <summary>
/// Gives the keyboard focus to the web view (it asks for it, and then clicks into the page like a user would). Avalonia's <c>Focus()</c> only focuses its own control; the native window of the browser
/// (Windows: WebView2) keeps the focus where it was, so after a dialog is closed the page would not get the keys. Windows only;
/// elsewhere it does nothing.
/// </summary>
internal static class WebViewKeyboardFocus
{
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const int MkLButton = 0x0001;
    private const string RenderWidgetClass = "Chrome_RenderWidgetHostHWND";

    public static void Give(NativeWebView webView)
    {
        if (!OperatingSystem.IsWindows() || webView.TryGetPlatformHandle() is not { } handle || handle.Handle == IntPtr.Zero)
        {
            return;
        }

        var target = FindRenderWidget(handle.Handle, depth: 0);
        if (target == IntPtr.Zero)
        {
            target = handle.Handle;
        }

        // The window of the page may belong to another thread (or process) than ours, and SetFocus works only on windows of the calling
        // thread's own input queue: so the queues are joined for the moment of the call.
        var ours = GetCurrentThreadId();
        var theirs = GetWindowThreadProcessId(target, out _);
        var joined = theirs != 0 && theirs != ours && AttachThreadInput(ours, theirs, true);
        try
        {
            SetFocus(target);
        }
        finally
        {
            if (joined)
            {
                AttachThreadInput(ours, theirs, false);
            }
        }

        // What a click of the user does: the browser takes the focus itself. The click lands in the top left corner of the page, where
        // there is nothing to click (the margin of the page); the page only gets the focus.
        var corner = (IntPtr)((2 << 16) | 2);
        PostMessageW(target, WmLButtonDown, (IntPtr)MkLButton, corner);
        PostMessageW(target, WmLButtonUp, IntPtr.Zero, corner);
    }

    // The window that draws the page is somewhere below the host window (the browser's own windows are nested).
    private static IntPtr FindRenderWidget(IntPtr parent, int depth)
    {
        if (depth > 6)
        {
            return IntPtr.Zero;
        }

        var child = IntPtr.Zero;
        while ((child = FindWindowExW(parent, child, null, null)) != IntPtr.Zero)
        {
            var name = new StringBuilder(64);
            if (GetClassNameW(child, name, name.Capacity) > 0 && name.ToString() == RenderWidgetClass)
            {
                return child;
            }

            var found = FindRenderWidget(child, depth + 1);
            if (found != IntPtr.Zero)
            {
                return found;
            }
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string? className, string? title);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr window, StringBuilder name, int max);

    [DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint from, uint to, [MarshalAs(UnmanagedType.Bool)] bool attach);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
