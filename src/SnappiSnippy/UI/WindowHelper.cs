using System.Windows;
using System.Windows.Interop;
using static SnappiSnippy.Services.NativeMethods;

namespace SnappiSnippy.UI;

internal static class WindowHelper
{
    /// <summary>
    /// Keeps the window visible to the user but out of every screenshot and recording.
    /// Call from SourceInitialized. Returns false if Windows refuses (needs Windows 10 2004 or later).
    /// </summary>
    public static bool ExcludeFromCapture(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        return hwnd != IntPtr.Zero && SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
    }

    /// <summary>Mouse clicks pass through the window; it never takes focus and stays out of Alt+Tab.</summary>
    public static void MakeClickThrough(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        int style = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, style | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
    }
}
