using System.Security.Cryptography;
using System.Text;
using ScreenLingo.Core.Settings;

namespace ScreenLingo.App.Services;

internal sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ScreenLingo.Desktop.ApiKey.v1");

    public bool IsAvailable => OperatingSystem.IsWindows();

    public string Protect(string plaintext)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows DPAPI 仅在 Windows 上可用。");
        }

        byte[] data = Encoding.UTF8.GetBytes(plaintext);
        byte[] encrypted = ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encrypted);
    }

    public string Unprotect(string protectedBase64)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows DPAPI 仅在 Windows 上可用。");
        }

        byte[] encrypted = Convert.FromBase64String(protectedBase64);
        byte[] plaintext = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(plaintext);
    }
}
