using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SnappiSnippy.Models;

namespace SnappiSnippy.Services;

public class SaveService(SettingsService settings)
{
    /// <summary>
    /// Saves the screenshot to the configured folder using screenshot_{ddmmyyyy}_{nn}, or shows a
    /// Save As dialog if no folder is set. Returns the saved path, or null if cancelled.
    /// </summary>
    public string? SaveScreenshot(Bitmap bitmap, string? folderOverride = null)
    {
        var s = settings.Current;
        string ext = s.ScreenshotFormat == ScreenshotFormat.Jpg ? "jpg" : "png";
        string? folder = folderOverride ?? s.ScreenshotFolder;

        string? path;
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
            path = Path.Combine(folder, NextFileName(folder, "screenshot", ext));
        }
        else
        {
            path = AskForPath("screenshot", ext);
            if (path is null) return null;
        }

        // The Save As dialog may let the user pick the other extension; honour it.
        bool jpeg = Path.GetExtension(path).Equals(".jpg", StringComparison.OrdinalIgnoreCase);

        if (jpeg)
        {
            // JPEG has no alpha; flatten onto white to avoid black artefacts.
            using var flat = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(flat)) { g.Clear(Color.White); g.DrawImage(bitmap, 0, 0); }
            flat.Save(path, ImageFormat.Jpeg);
        }
        else
        {
            bitmap.Save(path, ImageFormat.Png);
        }
        return path;
    }

    /// <summary>
    /// Chooses where a new video goes: the configured folder with video_{ddmmyyyy}_{nn}.mp4, or a Save As
    /// dialog if no folder is set. Returns null if the user cancels.
    /// </summary>
    public string? GetVideoPath(string? folderOverride = null)
    {
        string? folder = folderOverride ?? settings.Current.VideoFolder;
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, NextFileName(folder, "video", "mp4"));
        }

        var dlg = new SaveFileDialog
        {
            Title = "Save video",
            FileName = $"video_{DateTime.Now:ddMMyyyy}_01.mp4",
            Filter = "MP4 video (*.mp4)|*.mp4",
            DefaultExt = "mp4",
            AddExtension = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    /// <summary>Next free name "{prefix}_{ddmmyyyy}_{nn}.{ext}", counting across all extensions.</summary>
    public static string NextFileName(string folder, string prefix, string ext, DateTime? now = null)
    {
        string date = (now ?? DateTime.Now).ToString("ddMMyyyy");
        var pattern = new Regex($@"^{Regex.Escape(prefix)}_{date}_(\d+)\.", RegexOptions.IgnoreCase);

        int max = 0;
        foreach (var file in Directory.EnumerateFiles(folder, $"{prefix}_{date}_*"))
        {
            var m = pattern.Match(Path.GetFileName(file));
            if (m.Success && int.TryParse(m.Groups[1].Value, out int n) && n > max) max = n;
        }
        return $"{prefix}_{date}_{max + 1:00}.{ext}";
    }

    private static string? AskForPath(string prefix, string ext)
    {
        string date = DateTime.Now.ToString("ddMMyyyy");
        var dlg = new SaveFileDialog
        {
            Title = "Save screenshot",
            FileName = $"{prefix}_{date}_01.{ext}",
            Filter = "PNG image (*.png)|*.png|JPEG image (*.jpg)|*.jpg",
            FilterIndex = ext == "jpg" ? 2 : 1,
            DefaultExt = ext,
            AddExtension = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }
}
