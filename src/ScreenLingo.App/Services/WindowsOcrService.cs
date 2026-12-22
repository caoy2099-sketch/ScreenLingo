using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using ScreenLingo.Core.Layout;
using ScreenLingo.Core.Models;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace ScreenLingo.App.Services;

internal sealed record OcrLanguageOption(string Tag, string DisplayName);

/// <summary>
/// Runs 100% local Windows 10/11 WinRT OCR returning word/line bounding boxes merged into paragraph blocks.
/// Zero bundled model files and millisecond-level latency.
/// </summary>
internal sealed class WindowsOcrService
{
    public IReadOnlyList<OcrLanguageOption> GetAvailableLanguages()
    {
        var list = new List<OcrLanguageOption>
        {
            new("auto", "自动跟随 Windows 语言偏好")
        };

        try
        {
            foreach (var lang in OcrEngine.AvailableRecognizerLanguages)
            {
                list.Add(new OcrLanguageOption(lang.LanguageTag, $"{lang.DisplayName} ({lang.LanguageTag})"));
            }
        }
        catch
        {
            // Keep default entry if WinRT OCR enumeration is unavailable in a stripped environment.
        }

        return list;
    }

    public async Task<IReadOnlyList<OcrBlock>> RecognizeBlocksAsync(
        Bitmap bitmap,
        string preferredLanguageTag,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        cancellationToken.ThrowIfCancellationRequested();

        var engine = ResolveEngine(preferredLanguageTag);
        if (engine is null)
        {
            throw new InvalidOperationException(
                "未找到可用的 Windows 本地 OCR 语言包。请在“Windows 设置 → 时间和语言 → 语言和区域”中安装英文或所需语言包后重试。");
        }

        // Fast uncompressed in-memory BMP transfer to WinRT SoftwareBitmap (typically < 3ms, no temp files on disk).
        using var memoryStream = new MemoryStream();
        bitmap.Save(memoryStream, ImageFormat.Bmp);
        memoryStream.Position = 0;

        cancellationToken.ThrowIfCancellationRequested();

        using var ras = memoryStream.AsRandomAccessStream();
        var decoder = await BitmapDecoder.CreateAsync(ras).AsTask(cancellationToken).ConfigureAwait(false);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied).AsTask(cancellationToken).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        var ocrResult = await engine.RecognizeAsync(softwareBitmap).AsTask(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var lines = new List<OcrLineBox>(ocrResult.Lines.Count);
        foreach (var line in ocrResult.Lines)
        {
            if (line.Words.Count == 0)
            {
                continue;
            }

            var words = new List<OcrWordBox>(line.Words.Count);
            double minX = double.MaxValue;
            double minY = double.MaxValue;
            double maxRight = double.MinValue;
            double maxBottom = double.MinValue;

            foreach (var word in line.Words)
            {
                var r = word.BoundingRect;
                var wordRect = new PixelRect(
                    Math.Max(0, (int)Math.Floor(r.X)),
                    Math.Max(0, (int)Math.Floor(r.Y)),
                    Math.Max(1, (int)Math.Ceiling(r.Width)),
                    Math.Max(1, (int)Math.Ceiling(r.Height)));
                words.Add(new OcrWordBox(word.Text, wordRect));

                minX = Math.Min(minX, r.X);
                minY = Math.Min(minY, r.Y);
                maxRight = Math.Max(maxRight, r.X + r.Width);
                maxBottom = Math.Max(maxBottom, r.Y + r.Height);
            }

            var lineRect = new PixelRect(
                Math.Max(0, (int)Math.Floor(minX)),
                Math.Max(0, (int)Math.Floor(minY)),
                Math.Max(1, (int)Math.Ceiling(maxRight - minX)),
                Math.Max(1, (int)Math.Ceiling(maxBottom - minY)));

            lines.Add(new OcrLineBox(line.Text, lineRect, words));
        }

        return TextBlockMerger.MergeLines(lines);
    }

    private static OcrEngine? ResolveEngine(string preferredLanguageTag)
    {
        if (!string.IsNullOrWhiteSpace(preferredLanguageTag)
            && !preferredLanguageTag.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var lang = new Language(preferredLanguageTag.Trim());
                if (OcrEngine.IsLanguageSupported(lang))
                {
                    var specific = OcrEngine.TryCreateFromLanguage(lang);
                    if (specific is not null)
                    {
                        return specific;
                    }
                }
            }
            catch
            {
                // Fall back to English or user profile languages.
            }
        }

        var available = OcrEngine.AvailableRecognizerLanguages;
        if (available.Count == 0)
        {
            return null;
        }

        // If preferred is "auto", prefer user profile first; otherwise prefer English if available.
        var fromProfile = OcrEngine.TryCreateFromUserProfileLanguages();
        if (fromProfile is not null)
        {
            return fromProfile;
        }

        var english = available.FirstOrDefault(static l => l.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase));
        return OcrEngine.TryCreateFromLanguage(english ?? available[0]);
    }
}
