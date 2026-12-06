using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using static SnappiSnippy.Services.NativeMethods;

namespace SnappiSnippy.Services;

/// <param name="Enhance">Draw the pointer bigger and/or with a border.</param>
/// <param name="ScalePercent">100 = normal size.</param>
/// <param name="Border">Draw a coloured outline that follows the pointer's shape.</param>
/// <param name="BorderColor">Outline colour.</param>
/// <param name="BorderWidth">Outline thickness in pixels.</param>
public readonly record struct PointerOptions(bool Enhance, int ScalePercent, bool Border, Color BorderColor, int BorderWidth)
{
    public static PointerOptions Off => new(false, 100, false, Color.Empty, 0);

    /// <summary>False when the pointer would look exactly like the normal one.</summary>
    public bool NeedsRendering => Enhance && (ScalePercent != 100 || (Border && BorderWidth > 0));
}

/// <summary>
/// Draws the mouse pointer onto a bitmap, optionally enlarged and outlined.
///
/// Windows gives us a cursor as a handle that can only be drawn on top of something. To get a clean image
/// with real transparency (needed for scaling and for the outline), the cursor is drawn once on black and
/// once on white: the difference between the two reveals each pixel's transparency. The result is cached
/// until the cursor shape or the options change, so recording stays cheap.
/// </summary>
public sealed class PointerRenderer : IDisposable
{
    private readonly object _lock = new();
    private IntPtr _handle;
    private PointerOptions _options;
    private Bitmap? _image;
    private int _hotX, _hotY;

    /// <summary>The standard arrow, handy for previews.</summary>
    public static IntPtr ArrowCursor => LoadCursor(IntPtr.Zero, new IntPtr(IDC_ARROW));

    /// <summary>
    /// Draws the pointer so that its hotspot (the click point) lands on (hotspotX, hotspotY) in
    /// <paramref name="g"/>. Uses the plain Windows drawing when no enhancement is needed.
    /// </summary>
    public void Draw(Graphics g, int hotspotX, int hotspotY, IntPtr hCursor, PointerOptions options)
    {
        if (options.NeedsRendering && DrawEnhanced(g, hotspotX, hotspotY, hCursor, options))
            return;
        DrawPlain(g, hotspotX, hotspotY, hCursor);
    }

    private static void DrawPlain(Graphics g, int hotspotX, int hotspotY, IntPtr hCursor)
    {
        if (!GetIconInfo(hCursor, out var icon)) return;
        try
        {
            IntPtr hdc = g.GetHdc();
            try { DrawIconEx(hdc, hotspotX - icon.xHotspot, hotspotY - icon.yHotspot, hCursor, 0, 0, 0, IntPtr.Zero, DI_NORMAL); }
            finally { g.ReleaseHdc(hdc); }
        }
        finally
        {
            if (icon.hbmMask != IntPtr.Zero) DeleteObject(icon.hbmMask);
            if (icon.hbmColor != IntPtr.Zero) DeleteObject(icon.hbmColor);
        }
    }

    private bool DrawEnhanced(Graphics g, int hotspotX, int hotspotY, IntPtr hCursor, PointerOptions options)
    {
        lock (_lock)
        {
            if (_image is null || _handle != hCursor || _options != options)
            {
                var built = Build(hCursor, options);
                if (built is null) return false;

                _image?.Dispose();
                (_image, _hotX, _hotY) = built.Value;
                _handle = hCursor;
                _options = options;
            }

            var oldInterpolation = g.InterpolationMode;
            var oldOffset = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor; // 1:1 copy, keep it crisp
            g.PixelOffsetMode = PixelOffsetMode.Half;
            try
            {
                g.DrawImage(_image, new Rectangle(hotspotX - _hotX, hotspotY - _hotY, _image.Width, _image.Height));
            }
            finally
            {
                g.InterpolationMode = oldInterpolation;
                g.PixelOffsetMode = oldOffset;
            }
            return true;
        }
    }

    private static (Bitmap Image, int HotX, int HotY)? Build(IntPtr hCursor, PointerOptions o)
    {
        if (!GetIconInfo(hCursor, out var icon)) return null;
        try
        {
            // Native size of the cursor (monochrome cursors store AND+XOR masks stacked, so half the height).
            IntPtr source = icon.hbmColor != IntPtr.Zero ? icon.hbmColor : icon.hbmMask;
            if (GetObject(source, Marshal.SizeOf<BITMAP>(), out var bm) == 0) return null;
            int w = bm.bmWidth;
            int h = icon.hbmColor != IntPtr.Zero ? bm.bmHeight : bm.bmHeight / 2;
            if (w <= 0 || h <= 0 || w > 512 || h > 512) return null;

            double scale = Math.Clamp(o.ScalePercent, 100, 500) / 100.0;
            int sw = (int)Math.Round(w * scale);
            int sh = (int)Math.Round(h * scale);
            int margin = o.Border && o.BorderWidth > 0 ? o.BorderWidth + 2 : 0;

            using var native = RenderWithTransparency(hCursor, w, h);
            using var scaled = Scale(native, sw, sh);

            var result = new Bitmap(sw + 2 * margin, sh + 2 * margin, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                if (margin > 0)
                {
                    using var tinted = Tint(scaled, o.BorderColor);
                    DrawOutline(g, tinted, margin, o.BorderWidth);
                }
                g.DrawImage(scaled, new Rectangle(margin, margin, sw, sh));
            }

            return (result,
                (int)Math.Round(icon.xHotspot * scale) + margin,
                (int)Math.Round(icon.yHotspot * scale) + margin);
        }
        finally
        {
            if (icon.hbmMask != IntPtr.Zero) DeleteObject(icon.hbmMask);
            if (icon.hbmColor != IntPtr.Zero) DeleteObject(icon.hbmColor);
        }
    }

    /// <summary>Draws the cursor on black and on white and derives per-pixel transparency from the difference.</summary>
    private static Bitmap RenderWithTransparency(IntPtr hCursor, int w, int h)
    {
        using var onBlack = DrawOnBackground(hCursor, w, h, Color.Black);
        using var onWhite = DrawOnBackground(hCursor, w, h, Color.White);

        var rect = new Rectangle(0, 0, w, h);
        var result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var a = onBlack.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var b = onWhite.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var r = result.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            var black = new byte[a.Stride * h];
            var white = new byte[b.Stride * h];
            var output = new byte[r.Stride * h];
            Marshal.Copy(a.Scan0, black, 0, black.Length);
            Marshal.Copy(b.Scan0, white, 0, white.Length);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int ia = y * a.Stride + x * 4;
                    int ib = y * b.Stride + x * 4;
                    int io = y * r.Stride + x * 4;

                    // Opaque pixels look the same on both backgrounds; transparent ones differ by 255.
                    double diff = ((white[ib] - black[ia]) + (white[ib + 1] - black[ia + 1]) + (white[ib + 2] - black[ia + 2])) / 3.0;
                    double alpha = Math.Clamp(1.0 - diff / 255.0, 0.0, 1.0);
                    if (alpha < 0.004) continue; // fully transparent: leave as zeros

                    // What was drawn on black is the colour already multiplied by alpha; undo that.
                    output[io] = (byte)Math.Min(255, Math.Round(black[ia] / alpha));
                    output[io + 1] = (byte)Math.Min(255, Math.Round(black[ia + 1] / alpha));
                    output[io + 2] = (byte)Math.Min(255, Math.Round(black[ia + 2] / alpha));
                    output[io + 3] = (byte)Math.Round(alpha * 255);
                }
            }
            Marshal.Copy(output, 0, r.Scan0, output.Length);
        }
        finally
        {
            onBlack.UnlockBits(a);
            onWhite.UnlockBits(b);
            result.UnlockBits(r);
        }
        return result;
    }

    private static Bitmap DrawOnBackground(IntPtr hCursor, int w, int h, Color background)
    {
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(background);
        IntPtr hdc = g.GetHdc();
        try { DrawIconEx(hdc, 0, 0, hCursor, 0, 0, 0, IntPtr.Zero, DI_NORMAL); }
        finally { g.ReleaseHdc(hdc); }
        return bmp;
    }

    private static Bitmap Scale(Bitmap source, int w, int h)
    {
        var dest = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(dest);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.SmoothingMode = SmoothingMode.HighQuality;
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY); // no dark/light fringe at the edges
        g.DrawImage(source, new Rectangle(0, 0, w, h), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
        return dest;
    }

    /// <summary>A copy of the image where every visible pixel has the given colour (transparency is kept).</summary>
    private static Bitmap Tint(Bitmap source, Color color)
    {
        var matrix = new ColorMatrix(new[]
        {
            new[] { 0f, 0f, 0f, 0f, 0f },
            new[] { 0f, 0f, 0f, 0f, 0f },
            new[] { 0f, 0f, 0f, 0f, 0f },
            new[] { 0f, 0f, 0f, 1f, 0f },
            new[] { color.R / 255f, color.G / 255f, color.B / 255f, 0f, 1f },
        });
        var dest = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(dest);
        using var attributes = new ImageAttributes();
        attributes.SetColorMatrix(matrix);
        g.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height), 0, 0, source.Width, source.Height,
            GraphicsUnit.Pixel, attributes);
        return dest;
    }

    /// <summary>Stamps the tinted silhouette around a circle so it forms an outline of the given width.</summary>
    private static void DrawOutline(Graphics g, Bitmap silhouette, int margin, int width)
    {
        const int Directions = 32;
        var radii = width >= 4 ? new[] { width, width * 0.5 } : new double[] { width };
        foreach (double radius in radii)
        {
            for (int i = 0; i < Directions; i++)
            {
                double angle = 2 * Math.PI * i / Directions;
                int dx = (int)Math.Round(Math.Cos(angle) * radius);
                int dy = (int)Math.Round(Math.Sin(angle) * radius);
                g.DrawImage(silhouette, new Rectangle(margin + dx, margin + dy, silhouette.Width, silhouette.Height));
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _image?.Dispose();
            _image = null;
        }
    }
}
