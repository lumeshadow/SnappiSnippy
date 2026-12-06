using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SnappiSnippy.UI;

/// <summary>
/// Small non-activating popup in the bottom-right corner shown after a capture is saved.
/// Click it to open the file; it disappears by itself after a few seconds.
/// </summary>
public sealed class ToastWindow : Window
{
    private readonly string _path;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(6) };
    private bool _closing;

    public ToastWindow(string path, string title, bool copiedToClipboard, ImageSource? thumbnail = null)
    {
        _path = path;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false; // never steal focus from what the user is doing
        Topmost = true;
        Width = 384;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Opacity = 0;
        Cursor = Cursors.Hand;
        ToolTip = "Click to open";

        var thumb = new Image
        {
            Source = thumbnail ?? LoadThumbnail(path),
            Width = 120,
            Height = 76,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 12, 0),
        };

        var text = new StackPanel();
        text.Children.Add(new TextBlock { Text = title, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 14 });
        text.Children.Add(new TextBlock
        {
            Text = System.IO.Path.GetFileName(path),
            Foreground = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xC8)),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 2, 0, 0),
        });
        if (copiedToClipboard)
            text.Children.Add(new TextBlock
            {
                Text = "Copied to clipboard",
                Foreground = new SolidColorBrush(Color.FromRgb(0x8F, 0xD1, 0x9E)),
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 0),
            });

        var folder = new Button
        {
            Content = "Show in folder",
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Cursor = Cursors.Arrow,
        };
        folder.Click += (_, _) => { ShowInFolder(); Dismiss(); };
        text.Children.Add(folder);

        var close = new Button
        {
            Content = "✕",
            Padding = new Thickness(6, 1, 6, 1),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(6, 0, 0, 0),
            Cursor = Cursors.Arrow,
            ToolTip = "Dismiss",
        };
        close.Click += (_, _) => Dismiss();

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(text, 1);
        Grid.SetColumn(close, 2);
        grid.Children.Add(thumb);
        grid.Children.Add(text);
        grid.Children.Add(close);

        Content = new Border
        {
            Margin = new Thickness(12), // room for the shadow
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x26, 0x26, 0x26)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = 0.45 },
            Child = grid,
        };

        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 4;
            Top = wa.Bottom - ActualHeight - 4;
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
            _timer.Start();
        };

        // Keep it up while the mouse is over it.
        MouseEnter += (_, _) => _timer.Stop();
        MouseLeave += (_, _) => { if (!_closing) _timer.Start(); };
        _timer.Tick += (_, _) => Dismiss();
        Closed += (_, _) => _timer.Stop();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        // Buttons mark their own clicks as handled, so this only fires for the rest of the toast.
        Open();
        Dismiss();
    }

    private void Open()
    {
        try { Process.Start(new ProcessStartInfo(_path) { UseShellExecute = true }); }
        catch (Exception) { /* no default app for this file type: nothing useful to do */ }
    }

    private void ShowInFolder()
    {
        try { Process.Start("explorer.exe", $"/select,\"{_path}\""); }
        catch (Exception) { /* ignore */ }
    }

    private void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        _timer.Stop();
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }

    private static BitmapImage? LoadThumbnail(string path)
    {
        try
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad; // don't keep the file locked
            img.DecodePixelWidth = 240;
            img.UriSource = new Uri(path);
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
