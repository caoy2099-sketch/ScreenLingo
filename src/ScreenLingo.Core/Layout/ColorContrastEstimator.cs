using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Layout;

/// <summary>
/// Estimates a clean background fill color from perimeter samples and picks a WCAG-readable foreground text color.
/// </summary>
public static class ColorContrastEstimator
{
    public static readonly RgbColor LightText = new(245, 247, 250);
    public static readonly RgbColor DarkText = new(22, 25, 34);
    public static readonly RgbColor FallbackBackground = new(28, 32, 42);

    public static RgbColor EstimateMedianColor(IReadOnlyList<RgbColor> samples)
    {
        if (samples is null || samples.Count == 0)
        {
            return FallbackBackground;
        }

        int count = samples.Count;
        var reds = new byte[count];
        var greens = new byte[count];
        var blues = new byte[count];
        for (int i = 0; i < count; i++)
        {
            reds[i] = samples[i].R;
            greens[i] = samples[i].G;
            blues[i] = samples[i].B;
        }

        Array.Sort(reds);
        Array.Sort(greens);
        Array.Sort(blues);

        int mid = count / 2;
        return new RgbColor(reds[mid], greens[mid], blues[mid]);
    }

    public static double RelativeLuminance(RgbColor color)
    {
        static double Linearize(byte channel)
        {
            double s = channel / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linearize(color.R)
             + 0.7152 * Linearize(color.G)
             + 0.0722 * Linearize(color.B);
    }

    public static double ContrastRatio(RgbColor a, RgbColor b)
    {
        double la = RelativeLuminance(a);
        double lb = RelativeLuminance(b);
        double lighter = Math.Max(la, lb);
        double darker = Math.Min(la, lb);
        return (lighter + 0.05) / (darker + 0.05);
    }

    public static RgbColor ChooseForeground(RgbColor background)
    {
        double lightContrast = ContrastRatio(background, LightText);
        double darkContrast = ContrastRatio(background, DarkText);
        return lightContrast >= darkContrast ? LightText : DarkText;
    }

    public static (RgbColor Background, RgbColor Foreground) EstimatePair(IReadOnlyList<RgbColor> perimeterSamples)
    {
        var background = EstimateMedianColor(perimeterSamples);
        var foreground = ChooseForeground(background);
        return (background, foreground);
    }
}
