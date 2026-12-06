using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;
using DrawingRectangle = System.Drawing.Rectangle;
using static SnappiSnippy.Services.NativeMethods;

namespace SnappiSnippy.UI;

/// <summary>
/// Borderless, topmost window covering exactly one monitor. Shows a frozen copy of that monitor,
/// dimmed, and lets the user drag a rectangle. Reports the result in physical virtual-screen pixels.
/// </summary>
public sealed class RegionSelectorWindow : Window
{
    private const int MinSelectionPx = 4;

    private readonly DrawingRectangle _monitor;
    private readonly Shapes.Path _dim = new()
    {
        Fill = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)),
        IsHitTestVisible = false,
    };
    private readonly Shapes.Rectangle _border = new()
    {
        Stroke = Brushes.White,
        StrokeThickness = 1,
        StrokeDashArray = [4, 3],
        Visibility = Visibility.Collapsed,
        IsHitTestVisible = false,
    };
    private readonly Border _labelBox = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xCC, 0, 0, 0)),
        CornerRadius = new CornerRadius(3),
        Padding = new Thickness(6, 2, 6, 2),
        Visibility = Visibility.Collapsed,
        IsHitTestVisible = false,
    };
    private readonly TextBlock _label = new() { Foreground = Brushes.White, FontSize = 12 };
    private readonly Border _hint = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xCC, 0, 0, 0)),
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(10, 5, 10, 5),
        IsHitTestVisible = false,
        Child = new TextBlock
        {
            Text = "Drag to select an area  ·  Esc or right-click to cancel",
            Foreground = Brushes.White,
            FontSize = 13,
        },
    };

    private Point? _start;
    private bool _hasSelection;
    private Rect _selection;

    /// <summary>Raised with the chosen area (physical virtual-screen pixels), or null if cancelled.</summary>
    public event Action<DrawingRectangle?>? Finished;

    public RegionSelectorWindow(DrawingRectangle monitor, ImageSource frozenMonitorImage)
    {
        _monitor = monitor;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        Cursor = Cursors.Cross;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = monitor.X;
        Top = monitor.Y;
        Width = 300;
        Height = 300;

        _labelBox.Child = _label;
        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(_dim);
        canvas.Children.Add(_border);
        canvas.Children.Add(_labelBox);
        canvas.Children.Add(_hint);
        Canvas.SetLeft(_hint, 20);
        Canvas.SetTop(_hint, 20);

        var grid = new Grid();
        grid.Children.Add(new Image { Source = frozenMonitorImage, Stretch = Stretch.Fill });
        grid.Children.Add(canvas);
        Content = grid;

        // WPF positions in DIPs, which is unreliable with mixed DPI, so force the exact physical rect.
        SourceInitialized += (_, _) => PlaceOnMonitor();
        ContentRendered += (_, _) => PlaceOnMonitor();
        DpiChanged += (_, _) => PlaceOnMonitor();
        SizeChanged += (_, _) => UpdateVisuals();
    }

    private void PlaceOnMonitor()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, HWND_TOPMOST, _monitor.X, _monitor.Y, _monitor.Width, _monitor.Height, SWP_NOACTIVATE);
    }

    private void UpdateVisuals()
    {
        var full = new Rect(0, 0, ActualWidth, ActualHeight);
        if (!_hasSelection)
        {
            _dim.Data = new RectangleGeometry(full);
            _border.Visibility = Visibility.Collapsed;
            _labelBox.Visibility = Visibility.Collapsed;
            _hint.Visibility = Visibility.Visible;
            return;
        }

        // Dim everything except the selection, which stays bright.
        _dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude,
            new RectangleGeometry(full), new RectangleGeometry(_selection));

        _border.Visibility = Visibility.Visible;
        _border.Width = _selection.Width;
        _border.Height = _selection.Height;
        Canvas.SetLeft(_border, _selection.X);
        Canvas.SetTop(_border, _selection.Y);

        var phys = ToPhysicalLocal(_selection);
        _label.Text = $"{phys.Width} × {phys.Height}";
        _labelBox.Visibility = Visibility.Visible;
        _hint.Visibility = Visibility.Collapsed;
        Canvas.SetLeft(_labelBox, _selection.X);
        Canvas.SetTop(_labelBox, _selection.Y - 28 >= 0 ? _selection.Y - 28 : _selection.Y + 4);
    }

    /// <summary>Converts a DIP rect in this window to physical pixels relative to the window origin.</summary>
    private DrawingRectangle ToPhysicalLocal(Rect dip)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        int x0 = (int)Math.Round(dip.Left * dpi.DpiScaleX);
        int y0 = (int)Math.Round(dip.Top * dpi.DpiScaleY);
        int x1 = (int)Math.Round(dip.Right * dpi.DpiScaleX);
        int y1 = (int)Math.Round(dip.Bottom * dpi.DpiScaleY);
        x0 = Math.Clamp(x0, 0, _monitor.Width);
        y0 = Math.Clamp(y0, 0, _monitor.Height);
        x1 = Math.Clamp(x1, 0, _monitor.Width);
        y1 = Math.Clamp(y1, 0, _monitor.Height);
        return new DrawingRectangle(x0, y0, x1 - x0, y1 - y0);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _start = e.GetPosition(this);
        _hasSelection = false;
        CaptureMouse();
        UpdateVisuals();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_start is null || !IsMouseCaptured) return;

        var full = new Rect(0, 0, ActualWidth, ActualHeight);
        _selection = Rect.Intersect(new Rect(_start.Value, e.GetPosition(this)), full);
        _hasSelection = !_selection.IsEmpty;
        UpdateVisuals();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_start is null) return;
        _start = null;
        ReleaseMouseCapture();

        if (_hasSelection)
        {
            var local = ToPhysicalLocal(_selection);
            if (local.Width >= MinSelectionPx && local.Height >= MinSelectionPx)
            {
                local.Offset(_monitor.X, _monitor.Y);
                Finished?.Invoke(local);
                return;
            }
        }

        // Too small (a plain click): reset and let the user try again.
        _hasSelection = false;
        UpdateVisuals();
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) => Finished?.Invoke(null);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Finished?.Invoke(null);
    }
}
