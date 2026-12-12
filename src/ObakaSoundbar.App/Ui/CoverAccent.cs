using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ObakaSoundbar.Core.Media;

namespace ObakaSoundbar.Ui;

/// <summary>Decodes a cover to a 24 px thumbnail and asks <see cref="CoverColor"/> for an accent.</summary>
internal static class CoverAccent
{
    public static Color? From(byte[]? cover, bool lightTheme)
    {
        if (cover == null) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 24;
            bmp.StreamSource = new MemoryStream(cover);
            bmp.EndInit();
            var bgra = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
            bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
            return CoverColor.Pick(pixels, lightTheme) is { } c ? Color.FromRgb(c.R, c.G, c.B) : null;
        }
        catch (Exception) { return null; }   // undecodable cover: keep the Windows accent
    }
}
