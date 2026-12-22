using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ScreenLingo.Core.Layout;
using ScreenLingo.Core.Models;

namespace ScreenLingo.App.Services;

/// <summary>
/// Samples local perimeter pixels around each OCR block in the captured bitmap to match background color seamlessly.
/// </summary>
internal static class BitmapColorSampler
{
    public static IReadOnlyDictionary<int, (RgbColor Background, RgbColor Foreground)> SampleBlockColors(
        Bitmap bitmap,
        IReadOnlyList<OcrBlock> blocks)
    {
        var results = new Dictionary<int, (RgbColor, RgbColor)>(blocks.Count);
        if (blocks.Count == 0 || bitmap.Width <= 0 || bitmap.Height <= 0)
        {
            return results;
        }

        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = Math.Abs(data.Stride);
            int totalBytes = stride * bitmap.Height;
            var pixels = new byte[totalBytes];
            Marshal.Copy(data.Scan0, pixels, 0, totalBytes);

            foreach (var block in blocks)
            {
                var samples = CollectPerimeterSamples(pixels, bitmap.Width, bitmap.Height, stride, block.Bounds);
                results[block.Index] = ColorContrastEstimator.EstimatePair(samples);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return results;
    }

    private static List<RgbColor> CollectPerimeterSamples(
        byte[] pixels,
        int imgWidth,
        int imgHeight,
        int stride,
        PixelRect box)
    {
        var samples = new List<RgbColor>(64);

        int topY = Math.Clamp(box.Y - 2, 0, imgHeight - 1);
        int bottomY = Math.Clamp(box.Bottom + 1, 0, imgHeight - 1);
        int leftX = Math.Clamp(box.X - 2, 0, imgWidth - 1);
        int rightX = Math.Clamp(box.Right + 1, 0, imgWidth - 1);

        int minX = Math.Clamp(box.X, 0, imgWidth - 1);
        int maxX = Math.Clamp(box.Right - 1, minX, imgWidth - 1);
        int minY = Math.Clamp(box.Y, 0, imgHeight - 1);
        int maxY = Math.Clamp(box.Bottom - 1, minY, imgHeight - 1);

        int stepX = Math.Max(1, (maxX - minX) / 20);
        for (int x = minX; x <= maxX; x += stepX)
        {
            samples.Add(ReadPixel(pixels, stride, x, topY));
            samples.Add(ReadPixel(pixels, stride, x, bottomY));
        }

        int stepY = Math.Max(1, (maxY - minY) / 10);
        for (int y = minY; y <= maxY; y += stepY)
        {
            samples.Add(ReadPixel(pixels, stride, leftX, y));
            samples.Add(ReadPixel(pixels, stride, rightX, y));
        }

        return samples;
    }

    private static RgbColor ReadPixel(byte[] pixels, int stride, int x, int y)
    {
        int offset = y * stride + x * 4;
        if (offset < 0 || offset + 2 >= pixels.Length)
        {
            return ColorContrastEstimator.FallbackBackground;
        }

        // Format32bppArgb in memory on little-endian x64 is B, G, R, A.
        return new RgbColor(pixels[offset + 2], pixels[offset + 1], pixels[offset]);
    }
}
