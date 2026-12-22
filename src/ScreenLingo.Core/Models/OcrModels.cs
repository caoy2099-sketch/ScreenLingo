namespace ScreenLingo.Core.Models;

public sealed record OcrWordBox(string Text, PixelRect Bounds);

public sealed record OcrLineBox(
    string Text,
    PixelRect Bounds,
    IReadOnlyList<OcrWordBox> Words);

public sealed record OcrBlock(
    int Index,
    string SourceText,
    PixelRect Bounds,
    double AverageLineHeight,
    int LineCount);

public sealed record TranslatedBlock(
    int Index,
    string SourceText,
    string TranslatedText,
    PixelRect SourceBounds,
    DipRect OverlayBounds,
    double FontSize,
    bool IsSingleLine,
    RgbColor BackgroundColor,
    RgbColor ForegroundColor);
