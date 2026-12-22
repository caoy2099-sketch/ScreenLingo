using Microsoft.Win32;
using ScreenLingo.Core.System;

namespace ScreenLingo.App.Services;

internal sealed record ShellIntegrationStatus(bool Supported, bool Installed, string ErrorMessage);

/// <summary>
/// Installs or cleanly removes per-user HKCU Explorer desktop/folder background context-menu items.
/// Zero HKLM writes, zero services, zero startup entries, zero admin privileges required.
/// </summary>
internal sealed class WindowsShellIntegrationService
{
    public bool IsSupported => OperatingSystem.IsWindows();
    public bool IsInstalled { get; private set; }
    public string LastError { get; private set; } = string.Empty;

    public ShellIntegrationStatus GetStatus() => new(IsSupported, IsInstalled, LastError);

    public ShellIntegrationStatus Apply(bool enabled) => enabled ? Install() : Remove();

    public ShellIntegrationStatus Install()
    {
        if (!OperatingSystem.IsWindows())
        {
            IsInstalled = false;
            LastError = string.Empty;
            return GetStatus();
        }

        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
            {
                throw new InvalidOperationException("无法确定当前可执行文件路径。");
            }

            var entries = ShellIntegrationPlan.BuildInstallEntries(exePath);
            foreach (var entry in entries)
            {
                using var verbKey = Registry.CurrentUser.CreateSubKey(entry.SubKeyPath, writable: true)
                    ?? throw new InvalidOperationException($"无法创建注册表项 {entry.SubKeyPath}。");
                verbKey.SetValue(string.Empty, entry.MenuLabel, RegistryValueKind.String);
                verbKey.SetValue("Icon", entry.IconValue, RegistryValueKind.String);

                using var cmdKey = Registry.CurrentUser.CreateSubKey(entry.CommandSubKeyPath, writable: true)
                    ?? throw new InvalidOperationException($"无法创建命令项 {entry.CommandSubKeyPath}。");
                cmdKey.SetValue(string.Empty, entry.CommandValue, RegistryValueKind.String);
            }

            IsInstalled = true;
            LastError = string.Empty;
            return GetStatus();
        }
        catch (Exception ex)
        {
            IsInstalled = false;
            LastError = $"无法写入 Windows 右键菜单：{ex.Message}";
            return GetStatus();
        }
    }

    public ShellIntegrationStatus Remove()
    {
        if (!OperatingSystem.IsWindows())
        {
            IsInstalled = false;
            LastError = string.Empty;
            return GetStatus();
        }

        try
        {
            foreach (string subKeyPath in ShellIntegrationPlan.BuildRemoveKeyPaths())
            {
                Registry.CurrentUser.DeleteSubKeyTree(subKeyPath, throwOnMissingSubKey: false);
            }

            IsInstalled = false;
            LastError = string.Empty;
            return GetStatus();
        }
        catch (Exception ex)
        {
            LastError = $"无法移除 Windows 右键菜单：{ex.Message}";
            return GetStatus();
        }
    }
}
