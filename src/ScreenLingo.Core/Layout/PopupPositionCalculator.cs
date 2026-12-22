using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Layout;

/// <summary>
/// Positions compact cursor-side popups and region floating toolbars cleanly inside the active monitor work area.
/// </summary>
public static class PopupPositionCalculator
{
    public const double DefaultPopupWidth = 380;
    public const double MinPopupWidth = 280;
    public const double MinPopupHeight = 96;
    public const double MaxPopupHeight = 420;
    public const double CursorOffsetX = 14;
    public const double CursorOffsetY = 16;
    public const double ScreenGap = 8;

    public static DipRect ComputeCursorPopupBounds(
        ScreenPoint cursor,
        DipRect workArea,
        double requestedHeight = 180,
        double requestedWidth = DefaultPopupWidth)
    {
        double width = Math.Min(Math.Max(requestedWidth, MinPopupWidth), Math.Max(MinPopupWidth, workArea.Width - ScreenGap * 2));
        double height = Math.Min(Math.Clamp(requestedHeight, MinPopupHeight, MaxPopupHeight), Math.Max(MinPopupHeight, workArea.Height - ScreenGap * 2));

        double x = cursor.X + CursorOffsetX;
        double y = cursor.Y + CursorOffsetY;

        if (x + width > workArea.Right - ScreenGap)
        {
            x = cursor.X - width - CursorOffsetX;
        }

        if (y + height > workArea.Bottom - ScreenGap)
        {
            y = cursor.Y - height - CursorOffsetY;
        }

        return DisplayGeometry.ClampToWorkArea(new DipRect(x, y, width, height), workArea);
    }

    public static DipRect ComputeRegionOverlayWindowBounds(
        DipRect selectedRegionOnScreen,
        DipRect workArea,
        double toolbarHeight = 42,
        double minWindowWidth = 320,
        double minWindowHeight = 92)
    {
        double contentW = Math.Max(selectedRegionOnScreen.Width, minWindowWidth);
        double contentH = Math.Max(selectedRegionOnScreen.Height, minWindowHeight);
        double totalH = contentH + toolbarHeight + 8;

        double x = selectedRegionOnScreen.X;
        // Prefer placing toolbar right above the region if there's space; otherwise extend below.
        double y = selectedRegionOnScreen.Y - toolbarHeight - 4;
        if (y < workArea.Y + ScreenGap)
        {
            y = selectedRegionOnScreen.Y;
        }

        return DisplayGeometry.ClampToWorkArea(new DipRect(x, y, contentW, totalH), workArea);
    }

    public static DipRect ComputePopupResize(DipRect currentBounds, double requestedHeight, DipRect workArea)
    {
        double height = Math.Min(
            Math.Clamp(requestedHeight, MinPopupHeight, MaxPopupHeight),
            Math.Max(MinPopupHeight, workArea.Height - ScreenGap * 2));

        return DisplayGeometry.ClampToWorkArea(currentBounds with { Height = height }, workArea);
    }
}
