using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Layout;

/// <summary>
/// Computes in-place overlay boxes and readable font sizes so translated text covers the original OCR block cleanly.
/// </summary>
public static class OverlayLayoutCalculator
{
    public const double MinFontSize = 10.5;
    public const double MaxFontSize = 44.0;
    public const double HorizontalPaddingDip = 4.0;
    public const double VerticalPaddingDip = 2.0;

    public static (DipRect Bounds, double FontSize, bool IsSingleLine) ComputeBlockLayout(
        OcrBlock block,
        string translatedText,
        double dpiScaleX,
        double dpiScaleY,
        double canvasWidthDip,
        double canvasHeightDip)
    {
        double sx = dpiScaleX > 0.1 ? dpiScaleX : 1.0;
        double sy = dpiScaleY > 0.1 ? dpiScaleY : 1.0;

        double rawX = block.Bounds.X / sx;
        double rawY = block.Bounds.Y / sy;
        double rawW = Math.Max(12.0, block.Bounds.Width / sx);
        double rawH = Math.Max(14.0, block.Bounds.Height / sy);
        double lineHeightDip = Math.Max(12.0, block.AverageLineHeight / sy);

        // Add subtle padding so the patch fully masks anti-aliased edges of the original text.
        double paddedX = Math.Max(0, rawX - HorizontalPaddingDip);
        double paddedY = Math.Max(0, rawY - VerticalPaddingDip);
        double paddedW = Math.Min(canvasWidthDip - paddedX, rawW + HorizontalPaddingDip * 2);
        double paddedH = Math.Min(canvasHeightDip - paddedY, rawH + VerticalPaddingDip * 2);

        bool isSingleLine = block.LineCount <= 1 && !translatedText.Contains('\n');
        double preferredFont = Math.Clamp(lineHeightDip * 0.78, MinFontSize, MaxFontSize);

        // Estimate required visual width/height to prevent clipping short UI labels or dense paragraphs.
        double effectiveChars = EstimateVisualCharUnits(translatedText);
        double fontSize = preferredFont;

        if (isSingleLine)
        {
            double neededWidth = effectiveChars * fontSize + HorizontalPaddingDip * 2 + 4;
            if (neededWidth > paddedW)
            {
                // Allow modest horizontal expansion up to 30% (clamped to canvas) for short buttons/labels.
                double maxExpandW = Math.Min(canvasWidthDip - paddedX, Math.Max(paddedW * 1.32, paddedW + 24));
                if (neededWidth <= maxExpandW)
                {
                    paddedW = neededWidth;
                }
                else
                {
                    paddedW = maxExpandW;
                    double availableForText = Math.Max(16, paddedW - HorizontalPaddingDip * 2 - 2);
                    double fittedFont = availableForText / Math.Max(1.0, effectiveChars);
                    fontSize = Math.Clamp(fittedFont, MinFontSize, preferredFont);

                    // If even at minimum font size it doesn't fit on 1 line, allow wrapping and expand height slightly.
                    if (effectiveChars * fontSize > availableForText * 1.15)
                    {
                        isSingleLine = false;
                        int linesNeeded = Math.Clamp((int)Math.Ceiling((effectiveChars * fontSize) / availableForText), 2, 4);
                        double neededH = linesNeeded * (fontSize * 1.28) + VerticalPaddingDip * 2;
                        paddedH = Math.Min(canvasHeightDip - paddedY, Math.Max(paddedH, neededH));
                    }
                }
            }
        }
        else
        {
            fontSize = FitMultiLineFont(translatedText, paddedW - HorizontalPaddingDip * 2, paddedH - VerticalPaddingDip * 2, preferredFont);
            // If minimum font still overflows vertically, allow slight vertical breathing room.
            double estimatedH = EstimateWrappedHeight(translatedText, paddedW - HorizontalPaddingDip * 2, fontSize);
            if (estimatedH + VerticalPaddingDip * 2 > paddedH)
            {
                double maxH = Math.Min(canvasHeightDip - paddedY, Math.Max(paddedH * 1.28, paddedH + 22));
                paddedH = Math.Min(maxH, estimatedH + VerticalPaddingDip * 2);
            }
        }

        paddedW = Math.Max(16, Math.Min(paddedW, Math.Max(16, canvasWidthDip - paddedX)));
        paddedH = Math.Max(16, Math.Min(paddedH, Math.Max(16, canvasHeightDip - paddedY)));

        return (new DipRect(paddedX, paddedY, paddedW, paddedH), Math.Round(fontSize, 1), isSingleLine);
    }

    private static double FitMultiLineFont(string text, double innerWidth, double innerHeight, double startFont)
    {
        double width = Math.Max(24, innerWidth);
        double height = Math.Max(16, innerHeight);

        double font = startFont;
        while (font > MinFontSize)
        {
            if (EstimateWrappedHeight(text, width, font) <= height * 1.06)
            {
                return font;
            }

            font -= 0.75;
        }

        return MinFontSize;
    }

    private static double EstimateWrappedHeight(string text, double innerWidth, double fontSize)
    {
        double charsPerLine = Math.Max(1.0, innerWidth / Math.Max(1.0, fontSize));
        double totalLines = 0;
        foreach (string segment in text.Split('\n'))
        {
            double units = Math.Max(1.0, EstimateVisualCharUnits(segment));
            totalLines += Math.Ceiling(units / charsPerLine);
        }

        return totalLines * (fontSize * 1.28);
    }

    public static double EstimateVisualCharUnits(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        double units = 0;
        foreach (char c in text)
        {
            if (c is '\r' or '\n')
            {
                continue;
            }

            // CJK ideographs take ~1.0 em; Latin/digits/punctuation average ~0.58 em.
            units += c >= '\u2E80' ? 1.02 : 0.58;
        }

        return units;
    }
}
