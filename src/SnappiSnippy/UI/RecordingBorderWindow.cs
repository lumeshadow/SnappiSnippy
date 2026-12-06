using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DrawingRectangle = System.Drawing.Rectangle;
using static SnappiSnippy.Services.NativeMethods;

namespace SnappiSnippy.UI;

/// <summary>
/// Thin red outline drawn just outside the recorded area so you can see what is being captured.
/// Click-through, never focused, and excluded from capture (it also sits outside the area, so it is
/// never in the video either way).
/// </summary>
public sealed class RecordingBorderWindow : Window
{
    private const int OutsetPx = 6;

    private readonly DrawingRectangle _frame;

    public RecordingBorderWindow(DrawingRectangle recordedRegion)
    {
        _frame = DrawingRectangle.Inflate(recordedRegion, OutsetPx, OutsetPx);

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = _frame.X;
        Top = _frame.Y;
        Width = 100;
        Height = 100;

        Content = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x25, 0x3B)),
            BorderThickness = new Thickness(3),
        };

        SourceInitialized += (_, _) =>
        {
            WindowHelper.MakeClickThrough(this);
            WindowHelper.ExcludeFromCapture(this);
            Place();
        };
        ContentRendered += (_, _) => Place();
        DpiChanged += (_, _) => Place();
    }

    // Force the exact physical rectangle (WPF's DIP positioning is unreliable with mixed DPI).
    private void Place()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, HWND_TOPMOST, _frame.X, _frame.Y, _frame.Width, _frame.Height, SWP_NOACTIVATE);
    }
}
