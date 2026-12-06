using System.Drawing;
using System.Text.Json.Serialization;
using SnappiSnippy.Services;

namespace SnappiSnippy.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScreenshotFormat { Png, Jpg }

public class AppSettings
{
    /// <summary>Default folder for screenshots. Null/empty = show Save As dialog.</summary>
    public string? ScreenshotFolder { get; set; }

    /// <summary>Default folder for videos. Null/empty = show Save As dialog.</summary>
    public string? VideoFolder { get; set; }

    public ScreenshotFormat ScreenshotFormat { get; set; } = ScreenshotFormat.Png;

    public bool IncludeCursor { get; set; }

    // "Enhance pointer": only used while IncludeCursor is on.
    public bool EnhancePointer { get; set; }
    public int PointerScalePercent { get; set; } = 200;
    public bool PointerBorder { get; set; } = true;
    public string PointerBorderColor { get; set; } = "#FFD400";
    public int PointerBorderWidth { get; set; } = 3;

    /// <summary>Last mode picked on the toolbar: true = area, false = full screen.</summary>
    public bool LastCaptureArea { get; set; } = true;

    /// <summary>Last mode picked on the toolbar: true = video, false = screenshot.</summary>
    public bool LastCaptureVideo { get; set; }

    /// <summary>Also put every screenshot on the clipboard.</summary>
    public bool CopyToClipboard { get; set; } = true;

    public bool StartWithWindows { get; set; } = true;

    // Hotkey, stored as modifiers (Win32 MOD_* flags) + virtual key code.
    public uint HotkeyModifiers { get; set; } = 0x0002 | 0x0004; // Ctrl+Shift
    public uint HotkeyVirtualKey { get; set; } = 0x53;           // S

    /// <summary>The pointer settings as the renderer wants them, with out-of-range values clamped.</summary>
    public PointerOptions ToPointerOptions() => new(
        EnhancePointer,
        Math.Clamp(PointerScalePercent, 100, 500),
        PointerBorder,
        ParseColor(PointerBorderColor),
        Math.Clamp(PointerBorderWidth, 1, 10));

    public static Color ParseColor(string? text)
    {
        try { return ColorTranslator.FromHtml(text ?? ""); }
        catch (Exception) { return Color.FromArgb(0xFF, 0xD4, 0x00); } // fall back to the default yellow
    }
}
