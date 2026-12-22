using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using ScreenLingo.Core.Models;

namespace ScreenLingo.App.Services;

internal static class ThemeService
{
    public static bool IsSystemDarkMode()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? value = key?.GetValue("AppsUseLightTheme");
            return value is int intValue && intValue == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool ResolveDark(AppThemeMode mode) => mode switch
    {
        AppThemeMode.Dark => true,
        AppThemeMode.Light => false,
        _ => IsSystemDarkMode()
    };

    public static void ApplyToApplication(AppThemeMode mode)
    {
        var resources = System.Windows.Application.Current?.Resources;
        if (resources is null)
        {
            return;
        }

        bool dark = ResolveDark(mode);

        SetBrush(resources, "SurfaceBrush", dark ? "#161B24" : "#F8FAFC");
        SetBrush(resources, "CardBrush", dark ? "#1E2532" : "#FFFFFF");
        SetBrush(resources, "CardAltBrush", dark ? "#252E3E" : "#F1F5F9");
        SetBrush(resources, "BorderBrushTheme", dark ? "#334155" : "#DCE3EC");
        SetBrush(resources, "TextPrimaryBrush", dark ? "#F1F5F9" : "#0F172A");
        SetBrush(resources, "TextSecondaryBrush", dark ? "#94A3B8" : "#475569");
        SetBrush(resources, "AccentBrush", dark ? "#22D3EE" : "#0284C7");
        SetBrush(resources, "AccentHoverBrush", dark ? "#38BDF8" : "#0369A1");
        SetBrush(resources, "AccentTextBrush", dark ? "#082F49" : "#FFFFFF");
        SetBrush(resources, "DangerBrush", dark ? "#F87171" : "#DC2626");
        SetBrush(resources, "DangerBgBrush", dark ? "#3B1820" : "#FEF2F2");
        SetBrush(resources, "PillBgBrush", dark ? "#E6111827" : "#E6F8FAFC");
        SetBrush(resources, "PillBorderBrush", dark ? "#4D22D3EE" : "#4D0284C7");
    }

    private static void SetBrush(ResourceDictionary resources, string key, string hex)
    {
        var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
    }
}
