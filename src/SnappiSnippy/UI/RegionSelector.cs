using System.Drawing;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using SnappiSnippy.Services;
using DrawingRectangle = System.Drawing.Rectangle;
using DrawingPoint = System.Drawing.Point;

namespace SnappiSnippy.UI;

/// <summary>Shows a selection overlay on every monitor and returns the area the user picked.</summary>
public static class RegionSelector
{
    /// <param name="frozen">Screenshot of the whole virtual screen, taken just before this call.</param>
    /// <param name="virtualBounds">Virtual-screen rectangle that <paramref name="frozen"/> covers.</param>
    /// <returns>Chosen area in virtual-screen pixels, or null if cancelled.</returns>
    public static Task<DrawingRectangle?> SelectAsync(Bitmap frozen, DrawingRectangle virtualBounds)
    {
        var tcs = new TaskCompletionSource<DrawingRectangle?>();
        var windows = new List<RegionSelectorWindow>();
        var source = ImageConversion.ToBitmapSource(frozen);

        void Finish(DrawingRectangle? result)
        {
            if (!tcs.TrySetResult(result)) return;
            foreach (var w in windows) w.Close();
        }

        foreach (var monitor in MonitorService.GetMonitorBounds())
        {
            var crop = new CroppedBitmap(source,
                new Int32Rect(monitor.X - virtualBounds.X, monitor.Y - virtualBounds.Y, monitor.Width, monitor.Height));
            var window = new RegionSelectorWindow(monitor, crop);
            window.Finished += Finish;
            windows.Add(window);
        }

        foreach (var w in windows) w.Show();

        // Give keyboard focus (for Esc) to the overlay under the mouse.
        var cursor = MonitorService.GetCursorPosition();
        var monitors = MonitorService.GetMonitorBounds();
        for (int i = 0; i < windows.Count && i < monitors.Count; i++)
        {
            if (monitors[i].Contains(cursor))
            {
                windows[i].Activate();
                windows[i].Focus();
                break;
            }
        }

        return tcs.Task;
    }
}
