using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using static SnappiSnippy.Services.NativeMethods;

namespace SnappiSnippy.Services;

public class ScreenCaptureService(SettingsService settings)
{
    private readonly PointerRenderer _pointer = new();
    private CURSORINFO? _pinned;

    /// <summary>
    /// Remembers where the pointer is right now (position, shape, and so which monitor it is on). Captures use
    /// this instead of the live pointer until <see cref="UnpinPointer"/>, so "place the mouse, press the
    /// shortcut, click Capture" captures where the mouse was left, not where the toolbar button is.
    /// </summary>
    public void PinPointer()
    {
        var info = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        _pinned = GetCursorInfo(ref info) ? info : null;
    }

    public void UnpinPointer() => _pinned = null;

    /// <summary>The monitor that "full screen" refers to: where the pointer was pinned, else where it is now.</summary>
    public Rectangle GetTargetMonitor() =>
        _pinned is { } p
            ? MonitorService.GetMonitorAt(new Point(p.ptScreenPos.X, p.ptScreenPos.Y))
            : MonitorService.GetMonitorUnderCursor();

    /// <summary>"Full screen": captures the monitor the mouse pointer is on, in physical pixels.</summary>
    public Bitmap CaptureFullScreen(bool includeCursor) =>
        CaptureArea(GetTargetMonitor(), includeCursor);

    /// <summary>Captures every monitor as one big image. Used behind the area-selection overlay.</summary>
    public Bitmap CaptureVirtualScreen(bool includeCursor) =>
        CaptureArea(MonitorService.GetVirtualScreenBounds(), includeCursor);

    private Bitmap CaptureArea(Rectangle area, bool includeCursor)
    {
        var bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        CaptureRegion(g, area, includeCursor);
        return bmp;
    }

    /// <summary>Copies a physical-pixel screen region onto <paramref name="g"/> at (0,0), optionally with the pointer.</summary>
    public void CaptureRegion(Graphics g, Rectangle region, bool includeCursor)
    {
        g.CopyFromScreen(region.X, region.Y, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
        if (includeCursor)
            DrawCursor(g, region.X, region.Y);
    }

    private void DrawCursor(Graphics g, int originX, int originY)
    {
        CURSORINFO info;
        if (_pinned is { } pinned)
        {
            info = pinned;
        }
        else
        {
            info = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
            if (!GetCursorInfo(ref info)) return;
        }
        if ((info.flags & CURSOR_SHOWING) == 0) return;

        // Plain Windows drawing, or the enlarged / outlined version when "Enhance pointer" is on.
        _pointer.Draw(g, info.ptScreenPos.X - originX, info.ptScreenPos.Y - originY, info.hCursor,
            settings.Current.ToPointerOptions());
    }
}
