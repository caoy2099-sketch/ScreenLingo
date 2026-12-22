namespace ScreenLingo.Core.System;

public sealed record ShellMenuVerbSpec(string RegistryKeyName, string MenuLabel, string CliFlag);

public sealed record ShellRegistryEntry(
    string SubKeyPath,
    string CommandSubKeyPath,
    string MenuLabel,
    string CommandValue,
    string IconValue);

/// <summary>
/// Builds deterministic, strictly per-user (HKCU) Windows Explorer context-menu registration specs.
/// Never touches HKLM, startup entries, services, or file associations.
/// </summary>
public static class ShellIntegrationPlan
{
    public static IReadOnlyList<string> HkcuRoots { get; } =
    [
        @"Software\Classes\DesktopBackground\shell",
        @"Software\Classes\Directory\Background\shell"
    ];

    public static IReadOnlyList<ShellMenuVerbSpec> Actions { get; } =
    [
        new("ScreenLingoFullscreen", "截译 · 全屏屏幕翻译", "--quick-action=fullscreen"),
        new("ScreenLingoScreenshot", "截译 · 框选截屏翻译", "--quick-action=capture"),
        new("ScreenLingoClipboard", "截译 · 翻译剪贴板", "--quick-action=clipboard")
    ];

    public static string QuoteWindowsPath(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            throw new ArgumentException("程序路径不能为空。", nameof(executablePath));
        }

        string trimmed = executablePath.Trim();
        if (trimmed.Contains('"') || trimmed.Contains('\r') || trimmed.Contains('\n'))
        {
            throw new ArgumentException("程序路径包含无效字符。", nameof(executablePath));
        }

        return $"\"{trimmed}\"";
    }

    public static IReadOnlyList<ShellRegistryEntry> BuildInstallEntries(string executablePath)
    {
        string quotedExe = QuoteWindowsPath(executablePath);
        string iconValue = $"{quotedExe},0";
        var entries = new List<ShellRegistryEntry>(HkcuRoots.Count * Actions.Count);

        foreach (string root in HkcuRoots)
        {
            foreach (var action in Actions)
            {
                string keyPath = $@"{root}\{action.RegistryKeyName}";
                string cmdPath = $@"{keyPath}\command";
                string command = $"{quotedExe} {action.CliFlag}";
                entries.Add(new ShellRegistryEntry(keyPath, cmdPath, action.MenuLabel, command, iconValue));
            }
        }

        return entries;
    }

    public static IReadOnlyList<string> BuildRemoveKeyPaths()
    {
        var keys = new List<string>(HkcuRoots.Count * Actions.Count);
        foreach (string root in HkcuRoots)
        {
            foreach (var action in Actions)
            {
                keys.Add($@"{root}\{action.RegistryKeyName}");
            }
        }

        return keys;
    }
}
