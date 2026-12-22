using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Layout;

public static class DisplayGeometry
{
    public const int MinSelectionDipSize = 8;
    public const long MaxCapturePixels = 32_000_000;

    public static DipRect NormalizeViewportSelection(
        double x,
        double y,
        double width,
        double height,
        double viewportWidth,
        double viewportHeight)
    {
        if (!double.IsFinite(viewportWidth) || !double.IsFinite(viewportHeight) || viewportWidth <= 0 || viewportHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(viewportWidth), "屏幕尺寸无效。");
        }

        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(width) || !double.IsFinite(height))
        {
            throw new ArgumentOutOfRangeException(nameof(x), "选区坐标无效。");
        }

        double left = Math.Clamp(Math.Min(x, x + width), 0, viewportWidth);
        double top = Math.Clamp(Math.Min(y, y + height), 0, viewportHeight);
        double right = Math.Clamp(Math.Max(x, x + width), 0, viewportWidth);
        double bottom = Math.Clamp(Math.Max(y, y + height), 0, viewportHeight);

        double normalizedWidth = right - left;
        double normalizedHeight = bottom - top;
        if (normalizedWidth < MinSelectionDipSize || normalizedHeight < MinSelectionDipSize)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "选区太小，请重新框选。");
        }

        return new DipRect(left, top, normalizedWidth, normalizedHeight);
    }

    public static PixelRect ViewportSelectionToPixelCrop(
        DipRect viewportSelection,
        double viewportWidth,
        double viewportHeight,
        int imageWidth,
        int imageHeight)
    {
        if (viewportWidth <= 0 || viewportHeight <= 0 || imageWidth <= 0 || imageHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(imageWidth), "图像或视口尺寸无效。");
        }

        double scaleX = imageWidth / viewportWidth;
        double scaleY = imageHeight / viewportHeight;

        int left = Math.Clamp((int)Math.Floor(viewportSelection.X * scaleX), 0, imageWidth - 1);
        int top = Math.Clamp((int)Math.Floor(viewportSelection.Y * scaleY), 0, imageHeight - 1);
        int right = Math.Clamp((int)Math.Ceiling(viewportSelection.Right * scaleX), left + 1, imageWidth);
        int bottom = Math.Clamp((int)Math.Ceiling(viewportSelection.Bottom * scaleY), top + 1, imageHeight);

        int cropWidth = Math.Max(1, right - left);
        int cropHeight = Math.Max(1, bottom - top);

        if ((long)cropWidth * cropHeight > MaxCapturePixels)
        {
            throw new ArgumentOutOfRangeException(nameof(viewportSelection), "截图区域过大，请缩小选区。");
        }

        return new PixelRect(left, top, cropWidth, cropHeight);
    }

    public static DipRect PixelRectToDip(PixelRect pixelRect, double dpiScaleX, double dpiScaleY)
    {
        double sx = dpiScaleX > 0.1 ? dpiScaleX : 1.0;
        double sy = dpiScaleY > 0.1 ? dpiScaleY : 1.0;
        return new DipRect(
            pixelRect.X / sx,
            pixelRect.Y / sy,
            pixelRect.Width / sx,
            pixelRect.Height / sy);
    }

    public static DipRect ClampToWorkArea(DipRect rect, DipRect workArea)
    {
        double width = Math.Min(Math.Max(1, rect.Width), workArea.Width);
        double height = Math.Min(Math.Max(1, rect.Height), workArea.Height);
        double x = Math.Clamp(rect.X, workArea.X, Math.Max(workArea.X, workArea.Right - width));
        double y = Math.Clamp(rect.Y, workArea.Y, Math.Max(workArea.Y, workArea.Bottom - height));
        return new DipRect(x, y, width, height);
    }
}
