using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using SnappiSnippy.Services;

namespace SnappiSnippy.UI;

public static class ImageConversion
{
    /// <summary>Converts a GDI bitmap to a frozen WPF image (used for the overlay and the clipboard).</summary>
    public static BitmapSource ToBitmapSource(Bitmap bmp)
    {
        IntPtr hBitmap = bmp.GetHbitmap();
        try
        {
            var src = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally
        {
            NativeMethods.DeleteObject(hBitmap);
        }
    }
}
