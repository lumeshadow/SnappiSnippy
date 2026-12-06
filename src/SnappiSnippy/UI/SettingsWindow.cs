using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using SnappiSnippy.Models;
using SnappiSnippy.Services;
using Gdi = System.Drawing;

namespace SnappiSnippy.UI;

public sealed class SettingsWindow : Window
{
    private static readonly (string Name, string Hex)[] Swatches =
    [
        ("Yellow", "#FFD400"), ("Red", "#E5253B"), ("Orange", "#FF7A00"), ("Green", "#3DDC4A"),
        ("Cyan", "#00C8FF"), ("Magenta", "#E040FB"), ("White", "#FFFFFF"), ("Black", "#000000"),
    ];

    private static readonly Regex HexPattern = new("^#?[0-9A-Fa-f]{6}$");

    private readonly SettingsService _service;
    private readonly AppSettings _s;
    private readonly HotkeyService _hotkeys;
    private readonly PointerRenderer _previewRenderer = new();

    private readonly TextBox _hotkeyBox;
    private readonly TextBox _shotFolder;
    private readonly TextBox _videoFolder;
    private readonly ComboBox _format;
    private readonly CheckBox _pointer;
    private readonly CheckBox _enhance;
    private readonly StackPanel _enhanceOptions;
    private readonly Slider _sizeSlider;
    private readonly TextBlock _sizeValue;
    private readonly CheckBox _border;
    private readonly Slider _widthSlider;
    private readonly TextBlock _widthValue;
    private readonly TextBox _colorBox;
    private readonly List<Border> _swatchViews = new();
    private readonly Image _preview;
    private readonly CheckBox _copy;
    private readonly CheckBox _startup;

    private uint _mods;
    private uint _vk;
    private bool _ready; // false while the controls are being built

    public SettingsWindow(SettingsService service, HotkeyService hotkeys)
    {
        _service = service;
        _s = service.Current;
        _hotkeys = hotkeys;
        _mods = _s.HotkeyModifiers;
        _vk = _s.HotkeyVirtualKey;

        // Pause the global hotkey so pressing it in the box below does not open the toolbar.
        hotkeys.Unregister();
        Closed += (_, _) =>
        {
            hotkeys.Register(_s.HotkeyModifiers, _s.HotkeyVirtualKey);
            _previewRenderer.Dispose();
        };

        Title = "SnappiSnippy settings";
        Width = 540;
        SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Max(400, SystemParameters.WorkArea.Height - 24);
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var panel = new StackPanel { Margin = new Thickness(18, 4, 18, 8) };

        // Hotkey
        panel.Children.Add(Label("Capture shortcut"));
        _hotkeyBox = new TextBox
        {
            IsReadOnly = true,
            IsReadOnlyCaretVisible = false,
            Padding = new Thickness(6, 4, 6, 4),
            Text = HotkeyService.Format(_mods, _vk),
            ToolTip = "Click here, then press the key combination you want",
        };
        _hotkeyBox.PreviewKeyDown += OnHotkeyKeyDown;
        panel.Children.Add(_hotkeyBox);
        panel.Children.Add(Hint("Click the box and press the combination. It opens the capture toolbar."));

        // Folders
        _shotFolder = AddFolderRow(panel, "Screenshot folder", _s.ScreenshotFolder);
        _videoFolder = AddFolderRow(panel, "Video folder", _s.VideoFolder);
        panel.Children.Add(Hint("Leave a folder empty to be asked where to save each time."));

        // Format
        panel.Children.Add(Label("Screenshot format"));
        _format = new ComboBox { Width = 120, HorizontalAlignment = HorizontalAlignment.Left };
        _format.Items.Add("PNG");
        _format.Items.Add("JPG");
        _format.SelectedIndex = _s.ScreenshotFormat == ScreenshotFormat.Jpg ? 1 : 0;
        panel.Children.Add(_format);

        // Pointer
        panel.Children.Add(Label("Mouse pointer"));
        _pointer = new CheckBox { Content = "Include mouse pointer in captures", IsChecked = _s.IncludeCursor };
        panel.Children.Add(_pointer);

        _enhance = new CheckBox
        {
            Content = "Enhance pointer (larger, with a coloured border)",
            IsChecked = _s.EnhancePointer,
            Margin = new Thickness(24, 8, 0, 0),
        };
        panel.Children.Add(_enhance);

        _enhanceOptions = new StackPanel { Margin = new Thickness(48, 8, 0, 0) };

        // Size
        _sizeSlider = new Slider
        {
            Minimum = 100, Maximum = 500, TickFrequency = 25, SmallChange = 25, LargeChange = 50,
            IsSnapToTickEnabled = true, Value = Math.Clamp(_s.PointerScalePercent, 100, 500),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _sizeValue = ValueText();
        _enhanceOptions.Children.Add(SliderRow(new TextBlock { Text = "Size", VerticalAlignment = VerticalAlignment.Center }, _sizeSlider, _sizeValue));

        // Border width
        _border = new CheckBox { Content = "Border", IsChecked = _s.PointerBorder, VerticalAlignment = VerticalAlignment.Center };
        _widthSlider = new Slider
        {
            Minimum = 1, Maximum = 10, TickFrequency = 1, SmallChange = 1, LargeChange = 2,
            IsSnapToTickEnabled = true, Value = Math.Clamp(_s.PointerBorderWidth, 1, 10),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _widthValue = ValueText();
        _enhanceOptions.Children.Add(SliderRow(_border, _widthSlider, _widthValue));

        // Border colour: swatches + hex box
        var swatchRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        swatchRow.Children.Add(new TextBlock { Text = "Colour", Width = 86, VerticalAlignment = VerticalAlignment.Center });
        foreach (var (name, hex) in Swatches)
            swatchRow.Children.Add(MakeSwatch(name, hex));
        _colorBox = new TextBox
        {
            Width = 86,
            Padding = new Thickness(5, 3, 5, 3),
            Margin = new Thickness(8, 0, 0, 0),
            Text = NormalizeHex(_s.PointerBorderColor),
            ToolTip = "Any colour as #RRGGBB",
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        swatchRow.Children.Add(_colorBox);
        _enhanceOptions.Children.Add(swatchRow);

        // Live preview on a light and a dark background
        _preview = new Image
        {
            Width = 300, Height = 100, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left,
            SnapsToDevicePixels = true,
        };
        _enhanceOptions.Children.Add(new Border
        {
            Margin = new Thickness(0, 10, 0, 0),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x77, 0x77, 0x77)),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = _preview,
        });
        _enhanceOptions.Children.Add(Hint("Preview of how the pointer will look in screenshots and recordings."));
        panel.Children.Add(_enhanceOptions);

        // Other options
        _copy = new CheckBox { Content = "Copy screenshots to the clipboard", IsChecked = _s.CopyToClipboard, Margin = new Thickness(0, 18, 0, 0) };
        _startup = new CheckBox { Content = "Start SnappiSnippy with Windows", IsChecked = _s.StartWithWindows, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(_copy);
        panel.Children.Add(_startup);

        // Buttons stay visible at the bottom while the options scroll if the screen is small.
        var save = new Button { Content = "Save", IsDefault = true, Padding = new Thickness(20, 5, 20, 5) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(20, 5, 20, 5), Margin = new Thickness(8, 0, 0, 0) };
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { save, cancel },
        };
        var footer = new Grid { Margin = new Thickness(18, 10, 18, 16) };
        footer.Children.Add(new TextBlock
        {
            Text = $"{AppInfo.Name} v{AppInfo.Version}",
            Opacity = 0.6,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
        });
        footer.Children.Add(buttons);

        var root = new DockPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel });
        Content = root;

        // Wire up the pointer controls now that everything exists.
        _pointer.Checked += (_, _) => RefreshPointerState();
        _pointer.Unchecked += (_, _) => RefreshPointerState();
        _enhance.Checked += (_, _) => RefreshPointerState();
        _enhance.Unchecked += (_, _) => RefreshPointerState();
        _border.Checked += (_, _) => RefreshPointerState();
        _border.Unchecked += (_, _) => RefreshPointerState();
        _sizeSlider.ValueChanged += (_, _) => RefreshPointerState();
        _widthSlider.ValueChanged += (_, _) => RefreshPointerState();
        _colorBox.TextChanged += (_, _) => RefreshPointerState();

        _ready = true;
        RefreshPointerState();
    }

    // ---- pointer section -------------------------------------------------------------------------

    private void RefreshPointerState()
    {
        if (!_ready) return;

        bool pointerOn = _pointer.IsChecked == true;
        bool enhanceOn = pointerOn && _enhance.IsChecked == true;
        bool borderOn = enhanceOn && _border.IsChecked == true;

        _enhance.IsEnabled = pointerOn;
        _enhanceOptions.IsEnabled = enhanceOn;
        _enhanceOptions.Opacity = enhanceOn ? 1.0 : 0.45;
        _widthSlider.IsEnabled = borderOn;
        _widthValue.Opacity = borderOn ? 1.0 : 0.45;
        _colorBox.IsEnabled = borderOn;

        _sizeValue.Text = $"{(int)_sizeSlider.Value}%";
        _widthValue.Text = $"{(int)_widthSlider.Value} px";

        // Highlight the swatch matching the hex box, if any.
        string current = NormalizeHex(_colorBox.Text);
        for (int i = 0; i < _swatchViews.Count; i++)
        {
            bool selected = string.Equals(Swatches[i].Hex, current, StringComparison.OrdinalIgnoreCase);
            _swatchViews[i].BorderBrush = selected ? new SolidColorBrush(Color.FromRgb(0x60, 0xCD, 0xFF)) : Brushes.Transparent;
        }
        _colorBox.BorderBrush = HexPattern.IsMatch(_colorBox.Text.Trim()) ? SystemColors.ControlDarkBrush : Brushes.IndianRed;

        UpdatePreview();
    }

    private PointerOptions CurrentPointerOptions() => new(
        _pointer.IsChecked == true && _enhance.IsChecked == true,
        (int)_sizeSlider.Value,
        _border.IsChecked == true,
        AppSettings.ParseColor(NormalizeHex(_colorBox.Text)),
        (int)_widthSlider.Value);

    private void UpdatePreview()
    {
        var options = CurrentPointerOptions();
        // The preview always shows the pointer; enhancement only applies if it is switched on.
        var shown = options.Enhance ? options : PointerOptions.Off;

        using var bmp = new Gdi.Bitmap(300, 100, Gdi.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Gdi.Graphics.FromImage(bmp))
        {
            g.Clear(Gdi.Color.FromArgb(0xF2, 0xF2, 0xF2));
            using var dark = new Gdi.SolidBrush(Gdi.Color.FromArgb(0x1E, 0x1E, 0x1E));
            g.FillRectangle(dark, 150, 0, 150, 100);

            // A few fake "content" bars so the pointer is seen over something, not just a flat colour.
            using var barLight = new Gdi.SolidBrush(Gdi.Color.FromArgb(0xC4, 0xC4, 0xCC));
            using var barDark = new Gdi.SolidBrush(Gdi.Color.FromArgb(0x4A, 0x4A, 0x55));
            g.FillRectangle(barLight, 20, 70, 110, 10);
            g.FillRectangle(barDark, 170, 70, 110, 10);

            IntPtr arrow = PointerRenderer.ArrowCursor;
            _previewRenderer.Draw(g, 50, 20, arrow, shown);
            _previewRenderer.Draw(g, 200, 20, arrow, shown);
        }
        _preview.Source = ImageConversion.ToBitmapSource(bmp);
    }

    private static string NormalizeHex(string? text)
    {
        string t = (text ?? "").Trim();
        if (!HexPattern.IsMatch(t)) return t;
        return "#" + t.TrimStart('#').ToUpperInvariant();
    }

    private Border MakeSwatch(string name, string hex)
    {
        var view = new Border
        {
            Width = 24, Height = 24, Margin = new Thickness(0, 0, 5, 0),
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(2),
            BorderBrush = Brushes.Transparent,
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)),
            ToolTip = name,
            Cursor = Cursors.Hand,
        };
        // A thin inner outline so white / black swatches stay visible on any theme.
        view.Child = new Border
        {
            CornerRadius = new CornerRadius(2),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x80, 0x80, 0x80)),
        };
        view.MouseLeftButtonDown += (_, _) => _colorBox.Text = hex;
        _swatchViews.Add(view);
        return view;
    }

    private static TextBlock ValueText() => new()
    {
        Width = 52, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
    };

    private static Grid SliderRow(FrameworkElement label, Slider slider, TextBlock value)
    {
        var grid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(slider, 1);
        Grid.SetColumn(value, 2);
        grid.Children.Add(label);
        grid.Children.Add(slider);
        grid.Children.Add(value);
        return grid;
    }

    // ---- hotkey / save --------------------------------------------------------------------------

    private void OnHotkeyKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.None)
            return; // wait for the real key

        uint mods = 0;
        var m = Keyboard.Modifiers;
        if (m.HasFlag(ModifierKeys.Control)) mods |= HotkeyService.ModControl;
        if (m.HasFlag(ModifierKeys.Alt)) mods |= HotkeyService.ModAlt;
        if (m.HasFlag(ModifierKeys.Shift)) mods |= HotkeyService.ModShift;
        if (m.HasFlag(ModifierKeys.Windows)) mods |= HotkeyService.ModWin;

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (!HotkeyService.IsValid(mods, vk))
        {
            _hotkeyBox.Text = "Add Ctrl, Alt, Shift or Win to the key";
            return;
        }

        _mods = mods;
        _vk = vk;
        _hotkeyBox.Text = HotkeyService.Format(mods, vk);
    }

    private void Save()
    {
        if (!HexPattern.IsMatch(_colorBox.Text.Trim()))
        {
            MessageBox.Show(this, "The border colour must look like #RRGGBB, for example #FFD400.",
                "SnappiSnippy", MessageBoxButton.OK, MessageBoxImage.Warning);
            _colorBox.Focus();
            return;
        }

        // Try the new shortcut first; keep the window open if another app owns it.
        if (!_hotkeys.Register(_mods, _vk))
        {
            _hotkeys.Unregister();
            MessageBox.Show(this,
                $"{HotkeyService.Format(_mods, _vk)} is already used by another app. Please choose a different shortcut.",
                "SnappiSnippy", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _s.HotkeyModifiers = _mods;
        _s.HotkeyVirtualKey = _vk;
        _s.ScreenshotFolder = Normalize(_shotFolder.Text);
        _s.VideoFolder = Normalize(_videoFolder.Text);
        _s.ScreenshotFormat = _format.SelectedIndex == 1 ? ScreenshotFormat.Jpg : ScreenshotFormat.Png;
        _s.IncludeCursor = _pointer.IsChecked == true;
        _s.EnhancePointer = _enhance.IsChecked == true;
        _s.PointerScalePercent = (int)_sizeSlider.Value;
        _s.PointerBorder = _border.IsChecked == true;
        _s.PointerBorderWidth = (int)_widthSlider.Value;
        _s.PointerBorderColor = NormalizeHex(_colorBox.Text);
        _s.CopyToClipboard = _copy.IsChecked == true;
        _s.StartWithWindows = _startup.IsChecked == true;

        try
        {
            _service.Save();
            StartupService.Apply(_s.StartWithWindows);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save settings: {ex.Message}", "SnappiSnippy",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        Close();
    }

    private static string? Normalize(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static TextBlock Label(string text) => new()
    {
        Text = text,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, 14, 0, 4),
    };

    private static TextBlock Hint(string text) => new()
    {
        Text = text,
        Opacity = 0.65,
        FontSize = 11.5,
        Margin = new Thickness(0, 3, 0, 0),
        TextWrapping = TextWrapping.Wrap,
    };

    private TextBox AddFolderRow(StackPanel parent, string label, string? value)
    {
        parent.Children.Add(Label(label));

        var box = new TextBox
        {
            Text = value ?? "",
            IsReadOnly = true,
            Padding = new Thickness(6, 4, 6, 4),
            ToolTip = "Empty = ask where to save each time",
        };
        var browse = new Button { Content = "Browse...", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(6, 0, 0, 0) };
        var clear = new Button { Content = "Clear", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(6, 0, 0, 0) };

        browse.Click += (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = $"Choose {label.ToLowerInvariant()}" };
            if (Directory.Exists(box.Text)) dlg.InitialDirectory = box.Text;
            if (dlg.ShowDialog(this) == true) box.Text = dlg.FolderName;
        };
        clear.Click += (_, _) => box.Text = "";

        var row = new DockPanel();
        DockPanel.SetDock(clear, Dock.Right);
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(clear);
        row.Children.Add(browse);
        row.Children.Add(box);
        parent.Children.Add(row);
        return box;
    }
}
