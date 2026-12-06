using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace SnappiSnippy.UI;

/// <summary>Small floating bar opened by the hotkey: pick what to capture, then press Capture or Enter.</summary>
public sealed class CaptureToolbarWindow : Window
{
    private bool _video;
    private bool _area;
    private readonly ToggleButton _shotButton;
    private readonly ToggleButton _videoButton;
    private readonly Button _captureButton;
    private readonly ToggleButton _areaButton;
    private readonly ToggleButton _fullButton;
    private readonly CheckBox _pointer;
    private readonly CheckBox _enhance;

    /// <summary>Raised with (video, area, includePointer, enhancePointer) just before the toolbar closes.</summary>
    public event Action<bool, bool, bool, bool>? CaptureRequested;

    public CaptureToolbarWindow(bool video, bool area, bool includePointer, bool enhancePointer)
    {
        _video = video;
        _area = area;

        Title = "SnappiSnippy";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));

        var row = new StackPanel { Orientation = Orientation.Horizontal };

        // Mode: screenshot vs video.
        _shotButton = Segment("Screenshot", !video);
        _videoButton = Segment("Video", video);
        _shotButton.Click += (_, _) => SetVideo(false);
        _videoButton.Click += (_, _) => SetVideo(true);
        row.Children.Add(_shotButton);
        row.Children.Add(_videoButton);
        row.Children.Add(Spacer());

        // Scope: area vs full screen.
        _areaButton = Segment("Area", area);
        _fullButton = Segment("Full screen", !area);
        _fullButton.ToolTip = "The screen your mouse pointer is on";
        _areaButton.Click += (_, _) => SetArea(true);
        _fullButton.Click += (_, _) => SetArea(false);
        row.Children.Add(_areaButton);
        row.Children.Add(_fullButton);
        row.Children.Add(Spacer());

        _pointer = new CheckBox
        {
            Content = "Mouse pointer",
            IsChecked = includePointer,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(_pointer);

        // "Enhance" only makes sense while the pointer is captured.
        _enhance = new CheckBox
        {
            Content = "Enhance",
            IsChecked = enhancePointer,
            IsEnabled = includePointer,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            ToolTip = "Larger pointer with a coloured border (set size and colour in Settings)",
        };
        _pointer.Checked += (_, _) => _enhance.IsEnabled = true;
        _pointer.Unchecked += (_, _) => _enhance.IsEnabled = false;
        row.Children.Add(_enhance);
        row.Children.Add(Spacer());

        _captureButton = new Button
        {
            Content = video ? "Record" : "Capture",
            IsDefault = true, // Enter
            Padding = new Thickness(16, 5, 16, 5),
            MinWidth = 82,
            FontWeight = FontWeights.SemiBold,
        };
        _captureButton.Click += (_, _) => Capture();
        var close = new Button { Content = "✕", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Close (Esc)" };
        close.Click += (_, _) => Close();
        row.Children.Add(_captureButton);
        row.Children.Add(close);

        Content = new Border
        {
            Padding = new Thickness(10),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
            BorderThickness = new Thickness(1),
            Child = row,
        };

        // Top-centre of the primary work area.
        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + (wa.Width - ActualWidth) / 2;
            Top = wa.Top + 24;
        };
    }

    private void SetVideo(bool video)
    {
        _video = video;
        _shotButton.IsChecked = !video;
        _videoButton.IsChecked = video;
        _captureButton.Content = video ? "Record" : "Capture";
    }

    private void SetArea(bool area)
    {
        _area = area;
        _areaButton.IsChecked = area;
        _fullButton.IsChecked = !area;
    }

    private void Capture()
    {
        CaptureRequested?.Invoke(_video, _area, _pointer.IsChecked == true, _enhance.IsChecked == true);
        Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }

    private static ToggleButton Segment(string text, bool isChecked) => new()
    {
        Content = text,
        IsChecked = isChecked,
        Padding = new Thickness(12, 5, 12, 5),
        MinWidth = 70,
    };

    private static FrameworkElement Spacer() => new Border { Width = 14 };
}
