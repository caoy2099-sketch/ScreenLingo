using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using ScreenLingo.App.Interop;
using ScreenLingo.Core.Models;

namespace ScreenLingo.App.Services;

internal sealed class CapturedScreen : IDisposable
{
    public Bitmap Bitmap { get; }
    public DisplayMonitorInfo Monitor { get; }

    public CapturedScreen(Bitmap bitmap, DisplayMonitorInfo monitor)
    {
        Bitmap = bitmap;
        Monitor = monitor;
    }

    public Bitmap Crop(PixelRect cropRect)
    {
        int x = Math.Clamp(cropRect.X, 0, Math.Max(0, Bitmap.Width - 1));
        int y = Math.Clamp(cropRect.Y, 0, Math.Max(0, Bitmap.Height - 1));
        int width = Math.Clamp(cropRect.Width, 1, Bitmap.Width - x);
        int height = Math.Clamp(cropRect.Height, 1, Bitmap.Height - y);

        var target = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(target);
        g.DrawImage(Bitmap, new Rectangle(0, 0, width, height), new Rectangle(x, y, width, height), GraphicsUnit.Pixel);
        return target;
    }

    public void Dispose()
    {
        Bitmap.Dispose();
    }
}

internal sealed class ScreenCaptureService
{
    public ScreenPoint GetCursorDipPoint(out DisplayMonitorInfo activeMonitor)
    {
        NativeMethods.GetCursorPos(out var pt);
        activeMonitor = GetMonitorAtPhysicalPoint(pt);
        return new ScreenPoint(pt.X / activeMonitor.SafeScaleX, pt.Y / activeMonitor.SafeScaleY);
    }

    public DisplayMonitorInfo GetActiveMonitor()
    {
        NativeMethods.GetCursorPos(out var pt);
        return GetMonitorAtPhysicalPoint(pt);
    }

    public CapturedScreen CaptureActiveMonitor()
    {
        var monitor = GetActiveMonitor();
        var bounds = monitor.PhysicalBounds;
        var bitmap = CaptureRegionPhysical(bounds);
        return new CapturedScreen(bitmap, monitor);
    }

    public static Bitmap CaptureRegionPhysical(PixelRect physicalRect)
    {
        if (physicalRect.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(physicalRect), "截图尺寸无效。");
        }

        nint screenDc = NativeMethods.GetDC(nint.Zero);
        if (screenDc == nint.Zero)
        {
            throw new InvalidOperationException("无法获取屏幕设备上下文。");
        }

        nint memoryDc = nint.Zero;
        nint hBitmap = nint.Zero;
        nint oldObject = nint.Zero;

        try
        {
            memoryDc = NativeMethods.CreateCompatibleDC(screenDc);
            if (memoryDc == nint.Zero)
            {
                throw new InvalidOperationException("无法创建兼容内存 DC。");
            }

            hBitmap = NativeMethods.CreateCompatibleBitmap(screenDc, physicalRect.Width, physicalRect.Height);
            if (hBitmap == nint.Zero)
            {
                throw new InvalidOperationException("无法分配屏幕位图缓冲区。");
            }

            oldObject = NativeMethods.SelectObject(memoryDc, hBitmap);
            bool copied = NativeMethods.BitBlt(
                memoryDc,
                0,
                0,
                physicalRect.Width,
                physicalRect.Height,
                screenDc,
                physicalRect.X,
                physicalRect.Y,
                NativeMethods.SrcCopy | NativeMethods.CaptureBlt);

            if (!copied)
            {
                throw new InvalidOperationException($"屏幕捕获失败（Win32 错误 {Marshal.GetLastWin32Error()}）。");
            }

            using var rawBitmap = Image.FromHbitmap(hBitmap);
            var owned = new Bitmap(physicalRect.Width, physicalRect.Height, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(owned);
            g.DrawImageUnscaled(rawBitmap, 0, 0);
            return owned;
        }
        finally
        {
            if (oldObject != nint.Zero && memoryDc != nint.Zero)
            {
                NativeMethods.SelectObject(memoryDc, oldObject);
            }

            if (hBitmap != nint.Zero)
            {
                NativeMethods.DeleteObject(hBitmap);
            }

            if (memoryDc != nint.Zero)
            {
                NativeMethods.DeleteDC(memoryDc);
            }

            NativeMethods.ReleaseDC(nint.Zero, screenDc);
        }
    }

    public static BitmapSource ToFrozenBitmapSource(Bitmap bitmap)
    {
        nint hBitmap = bitmap.GetHbitmap();
        try
        {
            var source = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap,
                nint.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            NativeMethods.DeleteObject(hBitmap);
        }
    }

    private static DisplayMonitorInfo GetMonitorAtPhysicalPoint(NativeMethods.POINT pt)
    {
        nint hMonitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MonitorDefaultToNearest);
        var info = new NativeMethods.MONITORINFOEX
        {
            cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>()
        };

        if (!NativeMethods.GetMonitorInfo(hMonitor, ref info))
        {
            return new DisplayMonitorInfo(
                "PRIMARY",
                new PixelRect(0, 0, (int)SystemParameters.PrimaryScreenWidth, (int)SystemParameters.PrimaryScreenHeight),
                new PixelRect(0, 0, (int)SystemParameters.WorkArea.Width, (int)SystemParameters.WorkArea.Height),
                1.0,
                1.0);
        }

        double scaleX = 1.0;
        double scaleY = 1.0;
        if (NativeMethods.GetDpiForMonitor(hMonitor, NativeMethods.MdtEffectiveDpi, out uint dpiX, out uint dpiY) == 0
            && dpiX >= 72 && dpiY >= 72)
        {
            scaleX = dpiX / 96.0;
            scaleY = dpiY / 96.0;
        }

        var bounds = new PixelRect(
            info.rcMonitor.Left,
            info.rcMonitor.Top,
            Math.Max(1, info.rcMonitor.Right - info.rcMonitor.Left),
            Math.Max(1, info.rcMonitor.Bottom - info.rcMonitor.Top));

        var work = new PixelRect(
            info.rcWork.Left,
            info.rcWork.Top,
            Math.Max(1, info.rcWork.Right - info.rcWork.Left),
            Math.Max(1, info.rcWork.Bottom - info.rcWork.Top));

        return new DisplayMonitorInfo(info.szDevice ?? string.Empty, bounds, work, scaleX, scaleY);
    }
}
