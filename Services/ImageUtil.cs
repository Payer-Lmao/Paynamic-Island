using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Paynamic.Services;

internal static class ImageUtil
{
    /// <summary>Decode kecil + frozen: hemat memori dan aman lintas-thread.</summary>
    public static BitmapSource Decode(byte[] bytes, int pixelWidth)
    {
        using var ms = new MemoryStream(bytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.DecodePixelWidth = pixelWidth;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Warna aksen dari sampul: rata-rata berbobot (piksel jenuh lebih berpengaruh), dibuat cukup terang untuk latar hitam.</summary>
    public static Color Accent(BitmapSource src)
    {
        try
        {
            var scaled = new TransformedBitmap(src,
                new ScaleTransform(16.0 / src.PixelWidth, 16.0 / src.PixelHeight));
            var fmt = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);
            int w = fmt.PixelWidth, h = fmt.PixelHeight;
            var px = new byte[w * h * 4];
            fmt.CopyPixels(px, w * 4, 0);

            double r = 0, g = 0, b = 0, wt = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                double B = px[i], G = px[i + 1], R = px[i + 2];
                double mx = Math.Max(R, Math.Max(G, B)), mn = Math.Min(R, Math.Min(G, B));
                double sat = (mx - mn) / 255.0;
                double w1 = 0.1 + sat * sat * 3.0 + (mx / 255.0) * 0.3;
                r += R * w1; g += G * w1; b += B * w1; wt += w1;
            }
            if (wt <= 0) return Colors.White;
            r /= wt; g /= wt; b /= wt;

            double max = Math.Max(r, Math.Max(g, b));
            if (max < 170 && max > 1)
            {
                double k = 170 / max;
                r = Math.Min(255, r * k); g = Math.Min(255, g * k); b = Math.Min(255, b * k);
            }
            return Color.FromRgb((byte)r, (byte)g, (byte)b);
        }
        catch { return Colors.White; }
    }
}
