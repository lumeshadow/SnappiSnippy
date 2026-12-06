using System.Drawing;
using static SnappiSnippy.Services.NativeMethods;

namespace SnappiSnippy.Services;

public static class MonitorService
{
    /// <summary>Bounds of every monitor in physical pixels, in virtual-screen coordinates.</summary>
    public static List<Rectangle> GetMonitorBounds()
    {
        var result = new List<Rectangle>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr _, IntPtr _, ref RECT r, IntPtr _) =>
        {
            result.Add(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
            return true;
        }, IntPtr.Zero);
        return result;
    }

    public static Rectangle GetVirtualScreenBounds() => new(
        GetSystemMetrics(SM_XVIRTUALSCREEN), GetSystemMetrics(SM_YVIRTUALSCREEN),
        GetSystemMetrics(SM_CXVIRTUALSCREEN), GetSystemMetrics(SM_CYVIRTUALSCREEN));

    /// <summary>The monitor the mouse pointer is on (falls back to the first monitor).</summary>
    public static Rectangle GetMonitorUnderCursor() => GetMonitorAt(GetCursorPosition());

    /// <summary>The monitor containing the given screen point (falls back to the first monitor).</summary>
    public static Rectangle GetMonitorAt(Point point)
    {
        var all = GetMonitorBounds();
        foreach (var m in all)
            if (m.Contains(point)) return m;
        return all[0];
    }

    public static Point GetCursorPosition()
    {
        GetCursorPos(out var p);
        return new Point(p.X, p.Y);
    }
}
