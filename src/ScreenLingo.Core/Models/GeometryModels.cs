namespace ScreenLingo.Core.Models;

public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;
}

public readonly record struct DipRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;
}

public readonly record struct ScreenPoint(double X, double Y);

public readonly record struct RgbColor(byte R, byte G, byte B);

public readonly record struct DisplayMonitorInfo(
    string DeviceName,
    PixelRect PhysicalBounds,
    PixelRect PhysicalWorkArea,
    double DpiScaleX,
    double DpiScaleY)
{
    public double SafeScaleX => DpiScaleX > 0.1 ? DpiScaleX : 1.0;
    public double SafeScaleY => DpiScaleY > 0.1 ? DpiScaleY : 1.0;

    public DipRect DipBounds => new(
        PhysicalBounds.X / SafeScaleX,
        PhysicalBounds.Y / SafeScaleY,
        PhysicalBounds.Width / SafeScaleX,
        PhysicalBounds.Height / SafeScaleY);

    public DipRect DipWorkArea => new(
        PhysicalWorkArea.X / SafeScaleX,
        PhysicalWorkArea.Y / SafeScaleY,
        PhysicalWorkArea.Width / SafeScaleX,
        PhysicalWorkArea.Height / SafeScaleY);
}
