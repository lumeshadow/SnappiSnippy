using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using Hardcodet.Wpf.TaskbarNotification;
using SnappiSnippy.Models;
using SnappiSnippy.Services;
using SnappiSnippy.UI;

namespace SnappiSnippy;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private EventWaitHandle? _wakeSignal;
    private System.Drawing.Icon? _normalIcon;
    private System.Drawing.Icon? _recordingIcon;
    private TaskbarIcon? _tray;

    public SettingsService Settings { get; } = new();
    private ScreenCaptureService _capture = null!;
    private SaveService _save = null!;
    private HotkeyService? _hotkeys;
    private CaptureToolbarWindow? _toolbar;
    private SettingsWindow? _settingsWindow;
    private ToastWindow? _toast;
    private MenuItem? _stopRecordingItem;
    private readonly List<MenuItem> _captureItems = new();

    // Active recording (null when idle).
    private VideoRecorder? _recorder;
    private RecordingControlWindow? _recordingControls;
    private RecordingBorderWindow? _recordingBorder;
    private bool _quietRecording;
    private bool _toolbarCaptureRequested;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Last line of defence: log unexpected errors and keep the tray app alive instead of vanishing.
        DispatcherUnhandledException += (_, args) =>
        {
            ReportError(args.Exception);
            args.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogError(args.Exception);
            args.SetObserved();
        };

        // Dev/test switches: "--settings-file <path>" uses a separate settings file, and "--dev" runs an isolated
        // copy (no single-instance check, no global hotkey, no startup entry) next to a running SnappiSnippy.
        int settingsFileIdx = Array.IndexOf(e.Args, "--settings-file");
        if (settingsFileIdx >= 0 && settingsFileIdx + 1 < e.Args.Length)
            Settings.UseFile(e.Args[settingsFileIdx + 1]);
        bool isolated = e.Args.Contains("--dev");

        Settings.Load();
        _save = new SaveService(Settings);
        _capture = new ScreenCaptureService(Settings);

        // Dev/test switch: "--capture-now [folder]" takes one screenshot and exits.
        int idx = Array.IndexOf(e.Args, "--capture-now");
        if (idx >= 0)
        {
            string? folder = idx + 1 < e.Args.Length ? e.Args[idx + 1] : null;
            // Wait until the app is idle so Windows' "app starting" busy cursor is gone, like in real use.
            _ = Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(1500);
                TakeScreenshot(folder);
                Shutdown();
            });
            return;
        }

        // Dev/test switch: "--pointer-demo <png>" draws the standard arrow (tip at 100,80) on a synthetic grey image
        // using the current pointer settings, so the renderer can be checked without a live screen.
        int demoIdx = Array.IndexOf(e.Args, "--pointer-demo");
        if (demoIdx >= 0 && demoIdx + 1 < e.Args.Length)
        {
            using var demo = new Bitmap(300, 200, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(demo))
            {
                g.Clear(Color.FromArgb(0x70, 0x70, 0x78));
                using var renderer = new PointerRenderer();
                var options = Settings.Current.ToPointerOptions();
                renderer.Draw(g, 100, 80, PointerRenderer.ArrowCursor, options);
                using var tip = new Pen(Color.Lime);
                g.DrawLine(tip, 96, 80, 104, 80); // crosshair marking where the tip (hotspot) should be
                g.DrawLine(tip, 100, 76, 100, 84);
            }
            demo.Save(e.Args[demoIdx + 1], System.Drawing.Imaging.ImageFormat.Png);
            Shutdown();
            return;
        }

        // Dev/test switch: "--capture-area-now [folder]" shows the selector once, saves, and exits.
        int areaIdx = Array.IndexOf(e.Args, "--capture-area-now");
        if (areaIdx >= 0)
        {
            string? folder = areaIdx + 1 < e.Args.Length ? e.Args[areaIdx + 1] : null;
            _ = TakeAreaScreenshotAsync(folder).ContinueWith(_ => Dispatcher.Invoke(Shutdown));
            return;
        }

        // Dev/test switch: "--record-now <seconds> <folder> [x y w h]" records a fixed time and exits.
        // Without a rectangle it records the monitor under the mouse pointer.
        int recIdx = Array.IndexOf(e.Args, "--record-now");
        if (recIdx >= 0 && recIdx + 2 < e.Args.Length)
        {
            double seconds = double.Parse(e.Args[recIdx + 1], System.Globalization.CultureInfo.InvariantCulture);
            string folder = e.Args[recIdx + 2];
            Rectangle? fixedRegion = recIdx + 6 < e.Args.Length
                ? new Rectangle(int.Parse(e.Args[recIdx + 3]), int.Parse(e.Args[recIdx + 4]),
                                int.Parse(e.Args[recIdx + 5]), int.Parse(e.Args[recIdx + 6]))
                : null;
            _ = RunRecordingTestAsync(seconds, folder, fixedRegion);
            return;
        }

        if (!isolated)
        {
            _singleInstance = new Mutex(true, "SnappiSnippy.SingleInstance", out bool isFirst);
            _wakeSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "SnappiSnippy.Wake");
            if (!isFirst)
            {
                _wakeSignal.Set(); // tell the running copy to show its capture toolbar
                Shutdown();
                return;
            }

            var waiter = new Thread(() =>
            {
                while (_wakeSignal.WaitOne())
                    Dispatcher.BeginInvoke(ShowToolbarFromSecondLaunch);
            }) { IsBackground = true, Name = "SnappiSnippy wake listener" };
            waiter.Start();
        }

        if (!isolated) StartupService.Apply(Settings.Current.StartWithWindows);
        CreateTrayIcon();

        var cfg = Settings.Current;
        _hotkeys = new HotkeyService();
        _hotkeys.Pressed += ToggleToolbar;
        if (!isolated && !_hotkeys.Register(cfg.HotkeyModifiers, cfg.HotkeyVirtualKey))
            _tray?.ShowBalloonTip("SnappiSnippy",
                $"The shortcut {HotkeyService.Format(cfg.HotkeyModifiers, cfg.HotkeyVirtualKey)} is used by another app. Choose a different one in Settings.",
                BalloonIcon.Warning);

        // Dev/test switch: "--toast-demo <image>" copies the image to the clipboard and shows the toast for it.
        int toastIdx = Array.IndexOf(e.Args, "--toast-demo");
        if (toastIdx >= 0 && toastIdx + 1 < e.Args.Length)
        {
            string demo = e.Args[toastIdx + 1];
            using var demoBmp = new Bitmap(demo);
            ShowToast(demo, "Screenshot saved", Settings.Current.CopyToClipboard && TryCopyToClipboard(demoBmp));
        }

        // Dev/test switch: "--open-settings" opens the settings window right away.
        if (e.Args.Contains("--open-settings")) OpenSettings();

        // Dev/test switch: "--open-toolbar" opens the capture toolbar right away.
        if (e.Args.Contains("--open-toolbar")) ToggleToolbar();
    }

    private void ShowToolbarFromSecondLaunch()
    {
        if (_recorder is not null) return; // never interrupt a recording
        if (_toolbar is null) ToggleToolbar();
        else _toolbar.Activate();
    }

    private void ToggleToolbar()
    {
        // While recording, the hotkey (or tray double-click) is a quick way to stop.
        if (_recorder is not null)
        {
            _ = StopRecordingAsync();
            return;
        }

        if (_toolbar is not null)
        {
            _toolbar.Close();
            return;
        }

        // Remember where the pointer is now: the user is about to move it to click "Capture".
        _capture.PinPointer();
        _toolbarCaptureRequested = false;

        var cfg = Settings.Current;
        _toolbar = new CaptureToolbarWindow(cfg.LastCaptureVideo, cfg.LastCaptureArea, cfg.IncludeCursor, cfg.EnhancePointer);
        _toolbar.CaptureRequested += (video, area, pointer, enhance) =>
        {
            _toolbarCaptureRequested = true;
            OnCaptureRequested(video, area, pointer, enhance);
        };
        _toolbar.Closed += (_, _) =>
        {
            _toolbar = null;
            if (!_toolbarCaptureRequested) _capture.UnpinPointer(); // closed with Esc: nothing will use the snapshot
        };
        _toolbar.Show();
        _toolbar.Activate();
    }

    private void OnCaptureRequested(bool video, bool area, bool includePointer, bool enhancePointer)
    {
        var cfg = Settings.Current;
        cfg.LastCaptureVideo = video;
        cfg.LastCaptureArea = area;
        cfg.IncludeCursor = includePointer;
        cfg.EnhancePointer = enhancePointer;
        Settings.Save();

        if (video)
            _ = StartRecordingAsync(area);
        else
            _ = area ? TakeAreaScreenshotAsync() : TakeFullScreenshotAsync();
    }

    private async Task TakeFullScreenshotAsync()
    {
        await Task.Delay(300); // let the toolbar / menu disappear before we grab pixels
        TakeScreenshot();
    }

    private void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(Settings, _hotkeys!);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    private void TakeScreenshot(string? folderOverride = null)
    {
        try
        {
            using var bmp = _capture.CaptureFullScreen(Settings.Current.IncludeCursor);
            SaveAndNotify(bmp, folderOverride);
        }
        catch (Exception ex)
        {
            ReportError(ex);
        }
        finally
        {
            _capture.UnpinPointer();
        }
    }

    /// <summary>Freezes the screen, lets the user drag a rectangle, then saves just that area.</summary>
    private async Task TakeAreaScreenshotAsync(string? folderOverride = null)
    {
        try
        {
            await Task.Delay(300); // let the tray menu finish closing before we grab pixels
            using var frozen = _capture.CaptureVirtualScreen(Settings.Current.IncludeCursor);
            var bounds = MonitorService.GetVirtualScreenBounds();

            var selection = await RegionSelector.SelectAsync(frozen, bounds);
            if (selection is not { } area) return; // cancelled

            var relative = new Rectangle(area.X - bounds.X, area.Y - bounds.Y, area.Width, area.Height);
            using var cropped = frozen.Clone(relative, frozen.PixelFormat);
            SaveAndNotify(cropped, folderOverride);
        }
        catch (Exception ex)
        {
            ReportError(ex);
        }
        finally
        {
            _capture.UnpinPointer();
        }
    }

    private void SaveAndNotify(Bitmap bitmap, string? folderOverride)
    {
        string? path = _save.SaveScreenshot(bitmap, folderOverride);

        // A folder override only comes from the dev/test switches: leave the clipboard alone and show no toast.
        if (path is null || folderOverride is not null) return;

        bool copied = Settings.Current.CopyToClipboard && TryCopyToClipboard(bitmap);
        ShowToast(path, "Screenshot saved", copied);
    }

    private static bool TryCopyToClipboard(Bitmap bitmap)
    {
        try
        {
            Clipboard.SetImage(ImageConversion.ToBitmapSource(bitmap));
            return true;
        }
        catch (Exception)
        {
            return false; // clipboard held by another app: the file is saved, so don't fail the capture
        }
    }

    private void ShowToast(string path, string title, bool copied, System.Windows.Media.ImageSource? thumbnail = null)
    {
        _toast?.Close();
        var toast = new ToastWindow(path, title, copied, thumbnail);
        toast.Closed += (_, _) => { if (ReferenceEquals(_toast, toast)) _toast = null; };
        _toast = toast;
        toast.Show();
    }

    /// <summary>Picks the region, asks where to save if needed, then starts recording with a Stop bar.</summary>
    private async Task StartRecordingAsync(bool area, Rectangle? fixedRegion = null, string? folderOverride = null)
    {
        if (_recorder is not null) return;

        VideoRecorder? recorder = null;
        try
        {
            await Task.Delay(300); // let the toolbar / menu disappear first

            Rectangle region;
            if (fixedRegion is { } fixedArea)
            {
                region = fixedArea;
            }
            else if (area)
            {
                using var frozen = _capture.CaptureVirtualScreen(includeCursor: false);
                var selection = await RegionSelector.SelectAsync(frozen, MonitorService.GetVirtualScreenBounds());
                if (selection is not { } picked) return; // cancelled
                region = picked;
                await Task.Delay(250); // let the overlay finish closing so it is not in the first frames
            }
            else
            {
                // "Full screen" for video means the monitor the mouse was on when the shortcut was pressed.
                region = _capture.GetTargetMonitor();
            }

            string? path = _save.GetVideoPath(folderOverride);
            if (path is null) return; // cancelled in Save As

            recorder = new VideoRecorder(_capture, region, Settings.Current.IncludeCursor, path);

            // Show the Stop bar (and area outline) first so they are on screen from the very first frame.
            var monitor = MonitorService.GetMonitorBounds().FirstOrDefault(m => m.IntersectsWith(region));
            if (monitor.IsEmpty) monitor = MonitorService.GetMonitorUnderCursor();

            if (area || fixedRegion is not null)
            {
                _recordingBorder = new RecordingBorderWindow(region);
                _recordingBorder.Show();
            }
            _recordingControls = new RecordingControlWindow(monitor, () => recorder.Elapsed);
            _recordingControls.StopRequested += () => _ = StopRecordingAsync();
            _recordingControls.Show();
            await Task.Delay(150); // give the windows a moment to render (and apply capture exclusion)

            // From here on the pointer should move live, so drop the snapshot before the first frame.
            _capture.UnpinPointer();
            await recorder.StartAsync();
            _recorder = recorder;
            SetTrayRecording(true);
        }
        catch (Exception ex)
        {
            _recorder = null;
            CloseRecordingUi();
            recorder?.Dispose();
            ReportError(ex);
        }
        finally
        {
            _capture.UnpinPointer();
        }
    }

    private async Task StopRecordingAsync()
    {
        var recorder = _recorder;
        if (recorder is null) return;
        _recorder = null; // ignore repeated Stop clicks
        CloseRecordingUi();
        SetTrayRecording(false);

        try
        {
            await recorder.StopAsync();

            // Test runs (dev switch) save quietly, like the screenshot test switches.
            if (!_quietRecording)
            {
                var thumb = recorder.FirstFrame is { } frame ? ImageConversion.ToBitmapSource(frame) : null;
                ShowToast(recorder.Path, "Video saved", copied: false, thumb);
            }
        }
        catch (Exception ex)
        {
            ReportError(ex);
        }
        finally
        {
            recorder.Dispose();
        }
    }

    private void CloseRecordingUi()
    {
        _recordingControls?.Close();
        _recordingControls = null;
        _recordingBorder?.Close();
        _recordingBorder = null;
    }

    private async Task RunRecordingTestAsync(double seconds, string folder, Rectangle? region)
    {
        _quietRecording = true;
        await StartRecordingAsync(area: region is not null, fixedRegion: region, folderOverride: folder);
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        await StopRecordingAsync();
        Shutdown();
    }

    private static void LogError(Exception ex)
    {
        try
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnappiSnippy");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "error.log"), $"{DateTime.Now:O} {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { /* logging must never throw */ }
    }

    private static void ReportError(Exception ex)
    {
        LogError(ex);
        MessageBox.Show(ex.Message + "\n\nDetails were saved to %AppData%\\SnappiSnippy\\error.log.", "SnappiSnippy",
            MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private void CreateTrayIcon()
    {
        var menu = new ContextMenu();

        menu.Items.Add(MenuItem("Capture...", ToggleToolbar));
        menu.Items.Add(MenuItem("Area screenshot", () => _ = TakeAreaScreenshotAsync()));
        menu.Items.Add(MenuItem("Full-screen screenshot", () => _ = TakeFullScreenshotAsync()));
        menu.Items.Add(new Separator());
        _captureItems.Add(MenuItem("Record area", () => _ = StartRecordingAsync(area: true)));
        _captureItems.Add(MenuItem("Record full screen", () => _ = StartRecordingAsync(area: false)));
        foreach (var item in _captureItems) menu.Items.Add(item);
        _stopRecordingItem = MenuItem("Stop recording", () => _ = StopRecordingAsync());
        _stopRecordingItem.FontWeight = FontWeights.Bold;
        menu.Items.Add(_stopRecordingItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(MenuItem("Settings...", OpenSettings));
        menu.Items.Add(MenuItem("Exit", Shutdown));

        // Only one recording at a time: swap "Record..." for "Stop recording" while one is running.
        menu.Opened += (_, _) =>
        {
            bool recording = _recorder is not null;
            foreach (var item in _captureItems) item.Visibility = recording ? Visibility.Collapsed : Visibility.Visible;
            _stopRecordingItem!.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        };

        _tray = new TaskbarIcon
        {
            ToolTipText = $"{AppInfo.Name} v{AppInfo.Version}",
            Icon = _normalIcon = LoadTrayIcon("app.ico"),
            ContextMenu = menu,
        };
        _tray.TrayMouseDoubleClick += (_, _) => ToggleToolbar();
    }

    /// <summary>Loads an embedded .ico at the size the notification area wants (16px at 100% scale).</summary>
    private static System.Drawing.Icon LoadTrayIcon(string name)
    {
        int size = NativeMethods.GetSystemMetrics(49 /* SM_CXSMICON */);
        var stream = GetResourceStream(new Uri($"pack://application:,,,/Assets/{name}"))!.Stream;
        return new System.Drawing.Icon(stream, new System.Drawing.Size(size, size));
    }

    private void SetTrayRecording(bool recording)
    {
        if (_tray is null) return;
        _tray.Icon = recording ? (_recordingIcon ??= LoadTrayIcon("recording.ico")) : _normalIcon;
        _tray.ToolTipText = recording ? $"{AppInfo.Name} - recording" : $"{AppInfo.Name} v{AppInfo.Version}";
    }

    private static MenuItem MenuItem(string header, Action onClick)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => onClick();
        return item;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeys?.Dispose();
        _wakeSignal?.Dispose();
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
