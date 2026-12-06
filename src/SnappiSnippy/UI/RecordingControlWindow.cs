using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DrawingRectangle = System.Drawing.Rectangle;
using static SnappiSnippy.Services.NativeMethods;

namespace SnappiSnippy.UI;

/// <summary>
/// Floating "recording" bar with a timer and a Stop button. It is excluded from capture, so it can sit on
/// top of the recorded area (e.g. during a full-screen recording) without ending up in the video.
/// Drag it anywhere.
/// </summary>
public sealed class RecordingControlWindow : Window
{
    private readonly DrawingRectangle _monitor;
    private readonly Func<TimeSpan> _elapsed;
    private readonly TextBlock _time = new()
    {
        Foreground = Brushes.White,
        FontFamily = new FontFamily("Consolas"),
        FontSize = 15,
        VerticalAlignment = VerticalAlignment.Center,
        Text = "00:00",
    };
    private readonly Ellipse _dot = new() { Width = 11, Height = 11, Fill = Brushes.Red, Margin = new Thickness(0, 0, 8, 0) };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public event Action? StopRequested;

    /// <summary>False if Windows would not hide this bar from the recording (it would then be visible in the video).</summary>
    public bool ExcludedFromCapture { get; private set; }

    public RecordingControlWindow(DrawingRectangle monitor, Func<TimeSpan> elapsed)
    {
        _monitor = monitor;
        _elapsed = elapsed;

        Title = "SnappiSnippy recording";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = new SolidColorBrush(Color.FromRgb(0x7A, 0x0A, 0x1C));

        // Left part (dot + time) drags the window; the Stop button must stay clickable.
        var dragZone = new Border
        {
            Background = Brushes.Transparent,
            Padding = new Thickness(4, 0, 12, 0),
            Cursor = Cursors.SizeAll,
            ToolTip = "Drag to move",
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { _dot, _time },
            },
        };
        dragZone.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

        var stop = new Button
        {
            Content = "■  Stop",
            Padding = new Thickness(14, 5, 14, 5),
            FontWeight = FontWeights.SemiBold,
            ToolTip = "Stop recording",
        };
        stop.Click += (_, _) => StopRequested?.Invoke();

        Content = new Border
        {
            Padding = new Thickness(10),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xB0, 0x30, 0x40)),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { dragZone, stop },
            },
        };

        SourceInitialized += (_, _) => ExcludedFromCapture = WindowHelper.ExcludeFromCapture(this);
        Loaded += (_, _) =>
        {
            PlaceTopCentre();
            _timer.Start();
        };
        _timer.Tick += (_, _) => Tick();
        Closed += (_, _) => _timer.Stop();
    }

    private void PlaceTopCentre()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var dpi = VisualTreeHelper.GetDpi(this);
        int width = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
        int x = _monitor.X + (_monitor.Width - width) / 2;
        int y = _monitor.Y + (int)Math.Round(16 * dpi.DpiScaleY);
        SetWindowPos(hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private void Tick()
    {
        var t = _elapsed();
        _time.Text = t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");
        _dot.Opacity = (int)(t.TotalSeconds * 2) % 2 == 0 ? 1.0 : 0.25; // blink twice per second
    }
}
