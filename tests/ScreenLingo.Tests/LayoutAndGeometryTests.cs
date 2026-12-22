using ScreenLingo.Core.Layout;
using ScreenLingo.Core.Models;
using Xunit;

namespace ScreenLingo.Tests;

public sealed class LayoutAndGeometryTests
{
    [Fact]
    public void NormalizeViewportSelection_HandlesReverseDragAndClamping()
    {
        var rect = DisplayGeometry.NormalizeViewportSelection(
            x: 400, y: 300, width: -250, height: -120,
            viewportWidth: 1920, viewportHeight: 1080);

        Assert.Equal(150, rect.X);
        Assert.Equal(180, rect.Y);
        Assert.Equal(250, rect.Width);
        Assert.Equal(120, rect.Height);
    }

    [Fact]
    public void NormalizeViewportSelection_RejectsTinyRects()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DisplayGeometry.NormalizeViewportSelection(10, 10, 4, 4, 1920, 1080));
    }

    [Fact]
    public void ViewportSelectionToPixelCrop_ScalesAccuratelyOnHighDpi()
    {
        // 150% DPI monitor: 2880x1620 physical pixels, 1920x1080 DIPs
        var dipSelection = new DipRect(100, 200, 300, 150);
        var crop = DisplayGeometry.ViewportSelectionToPixelCrop(dipSelection, 1920, 1080, 2880, 1620);

        Assert.Equal(150, crop.X);
        Assert.Equal(300, crop.Y);
        Assert.Equal(450, crop.Width);
        Assert.Equal(225, crop.Height);
    }

    [Fact]
    public void TextBlockMerger_MergesWrappedParagraphLinesAndPreservesSeparateColumns()
    {
        var lines = new List<OcrLineBox>
        {
            // Left column wrapped paragraph (2 lines)
            new("TypeError: Cannot read properties", new PixelRect(40, 100, 360, 24), []),
            new("of undefined (reading 'status')", new PixelRect(42, 130, 310, 24), []),
            // Right column separate text at same Y
            new("Settings", new PixelRect(700, 100, 110, 24), []),
            // Separate paragraph further down
            new("Click retry to continue.", new PixelRect(40, 260, 240, 24), [])
        };

        var blocks = TextBlockMerger.MergeLines(lines);

        Assert.Equal(3, blocks.Count);
        Assert.Equal("TypeError: Cannot read properties of undefined (reading 'status')", blocks[0].SourceText);
        Assert.Equal(2, blocks[0].LineCount);
        Assert.Equal(new PixelRect(40, 100, 360, 54), blocks[0].Bounds);

        Assert.Equal("Settings", blocks[1].SourceText);
        Assert.Equal("Click retry to continue.", blocks[2].SourceText);
    }

    [Fact]
    public void TextBlockMerger_JoinsSameRowHorizontalFragmentsAndPreservesStackTraceNewlines()
    {
        var lines = new List<OcrLineBox>
        {
            new("Fatal", new PixelRect(20, 50, 50, 20), []),
            new("Error:", new PixelRect(78, 51, 56, 20), []),
            new("at main (index.js:42:7)", new PixelRect(20, 76, 220, 20), []),
            new("at startup (boot.js:10:2)", new PixelRect(20, 102, 230, 20), [])
        };

        var blocks = TextBlockMerger.MergeLines(lines);

        Assert.Single(blocks);
        Assert.Contains("Fatal Error:\nat main (index.js:42:7)\nat startup (boot.js:10:2)", blocks[0].SourceText);
    }

    [Fact]
    public void TextBlockMerger_DoesNotMergeSpacedShortSidebarMenuItems()
    {
        var lines = new List<OcrLineBox>
        {
            new("Home", new PixelRect(20, 100, 60, 20), []),
            new("Settings", new PixelRect(20, 132, 80, 20), []),
            new("About", new PixelRect(20, 164, 65, 20), [])
        };

        var blocks = TextBlockMerger.MergeLines(lines);

        Assert.Equal(3, blocks.Count);
    }

    [Fact]
    public void ColorContrastEstimator_PicksMedianAndHighContrastForeground()
    {
        // Dark IDE background with one white outlier pixel on the border
        var darkSamples = new List<RgbColor>
        {
            new(30, 30, 30),
            new(31, 31, 31),
            new(29, 30, 32),
            new(30, 30, 30),
            new(255, 255, 255)
        };

        var (darkBg, darkFg) = ColorContrastEstimator.EstimatePair(darkSamples);
        Assert.Equal(new RgbColor(30, 30, 31), darkBg);
        Assert.Equal(ColorContrastEstimator.LightText, darkFg);
        Assert.True(ColorContrastEstimator.ContrastRatio(darkBg, darkFg) > 10.0);

        // White web page background
        var lightSamples = new List<RgbColor>
        {
            new(250, 250, 252),
            new(255, 255, 255),
            new(248, 250, 252)
        };

        var (lightBg, lightFg) = ColorContrastEstimator.EstimatePair(lightSamples);
        Assert.Equal(ColorContrastEstimator.DarkText, lightFg);
        Assert.True(ColorContrastEstimator.ContrastRatio(lightBg, lightFg) > 12.0);
    }

    [Fact]
    public void OverlayLayoutCalculator_KeepsBlocksInsideCanvasAndReadable()
    {
        var block = new OcrBlock(0, "Save", new PixelRect(1840, 20, 60, 28), 28, 1);
        var (bounds, fontSize, _) = OverlayLayoutCalculator.ComputeBlockLayout(
            block,
            "保存所有更改",
            dpiScaleX: 1.0,
            dpiScaleY: 1.0,
            canvasWidthDip: 1920,
            canvasHeightDip: 1080);

        Assert.True(bounds.X >= 0);
        Assert.True(bounds.Right <= 1920);
        Assert.True(bounds.Bottom <= 1080);
        Assert.InRange(fontSize, OverlayLayoutCalculator.MinFontSize, OverlayLayoutCalculator.MaxFontSize);
    }

    [Fact]
    public void PopupPositionCalculator_FlipsNearBottomRightScreenEdge()
    {
        var workArea = new DipRect(0, 0, 1920, 1040);
        var cursorNearCorner = new ScreenPoint(1880, 1000);

        var popup = PopupPositionCalculator.ComputeCursorPopupBounds(cursorNearCorner, workArea, requestedHeight: 200);

        Assert.True(popup.Right <= workArea.Right);
        Assert.True(popup.Bottom <= workArea.Bottom);
        Assert.True(popup.X < cursorNearCorner.X);
        Assert.True(popup.Y < cursorNearCorner.Y);
    }

    [Fact]
    public void PopupPositionCalculator_HandlesNegativeOriginSecondaryMonitor()
    {
        var leftMonitorWorkArea = new DipRect(-1920, 0, 1920, 1040);
        var cursor = new ScreenPoint(-100, 960);

        var popup = PopupPositionCalculator.ComputeCursorPopupBounds(cursor, leftMonitorWorkArea, requestedHeight: 220);

        Assert.True(popup.X >= leftMonitorWorkArea.X);
        Assert.True(popup.Right <= leftMonitorWorkArea.Right);
        Assert.True(popup.Bottom <= leftMonitorWorkArea.Bottom);
    }

    [Fact]
    public void OverlayLayoutCalculator_ShrinksFontToFitDenseMultiLineParagraph()
    {
        var block = new OcrBlock(
            0,
            "A long multi-line error paragraph",
            new PixelRect(100, 100, 260, 72),
            AverageLineHeight: 34,
            LineCount: 2);

        var (bounds, fontSize, isSingleLine) = OverlayLayoutCalculator.ComputeBlockLayout(
            block,
            "这是一段信息量比较密集的多行中文错误说明文本，需要自动缩小字号以保证在原选区范围内完整可读。",
            dpiScaleX: 1.0,
            dpiScaleY: 1.0,
            canvasWidthDip: 1920,
            canvasHeightDip: 1080);

        Assert.False(isSingleLine);
        Assert.True(fontSize < 26.0);
        Assert.True(fontSize >= OverlayLayoutCalculator.MinFontSize);
        Assert.True(bounds.Right <= 1920 && bounds.Bottom <= 1080);
    }

    [Fact]
    public void PopupPositionCalculator_ClampsRegionOverlayWindowNearTopOfScreen()
    {
        var workArea = new DipRect(0, 0, 1920, 1040);
        var topRegion = new DipRect(200, 10, 420, 200);

        var win = PopupPositionCalculator.ComputeRegionOverlayWindowBounds(topRegion, workArea);

        Assert.True(win.Y >= workArea.Y);
        Assert.True(win.Width >= topRegion.Width);
        Assert.True(win.Height > topRegion.Height);
    }
}
