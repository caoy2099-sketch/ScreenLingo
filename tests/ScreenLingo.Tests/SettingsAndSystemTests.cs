using System.Text;
using ScreenLingo.Core.Models;
using ScreenLingo.Core.Settings;
using ScreenLingo.Core.System;
using Xunit;

namespace ScreenLingo.Tests;

public sealed class SettingsAndSystemTests
{
    private sealed class FakeSecretProtector : ISecretProtector
    {
        public bool IsAvailable { get; set; } = true;
        public string Protect(string plaintext) => Convert.ToBase64String(Encoding.UTF8.GetBytes("ENC:" + plaintext));
        public string Unprotect(string protectedBase64)
        {
            string raw = Encoding.UTF8.GetString(Convert.FromBase64String(protectedBase64));
            if (!raw.StartsWith("ENC:", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Corrupted cipher");
            }

            return raw[4..];
        }
    }

    [Fact]
    public void SettingsStore_EncryptsApiKeyAndClearsItWhenEndpointOriginChanges()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"screenlingo-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string filePath = Path.Combine(tempDir, "settings.json");

        try
        {
            var protector = new FakeSecretProtector();
            var store = new SettingsStore(filePath, protector);

            var initial = AppSettings.Default with
            {
                Provider = TranslationProviderKind.OpenAI,
                OpenAIEndpoint = "https://api.one.example/v1",
                OpenAIModel = "gpt-4o-mini"
            };

            store.Save(initial, newApiKey: "sk-secret-123");

            // Confirm plaintext secret is never written to disk.
            string diskJson = File.ReadAllText(filePath);
            Assert.DoesNotContain("sk-secret-123", diskJson);
            Assert.Contains("apiKeyEncrypted", diskJson);

            // Reloading decrypts secret cleanly.
            var reloaded = new SettingsStore(filePath, protector);
            Assert.Equal("sk-secret-123", reloaded.GetCurrent().ApiKey);
            Assert.True(reloaded.GetCurrent().HasStoredApiKey);

            // Changing OpenAI endpoint origin clears stored API key automatically.
            reloaded.Save(initial with { OpenAIEndpoint = "https://api.two.example/v1" });
            Assert.Equal(string.Empty, reloaded.GetCurrent().ApiKey);
            Assert.False(reloaded.GetCurrent().HasStoredApiKey);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void SettingsStore_FailsClosedWhenEncryptionUnavailable()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"screenlingo-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string filePath = Path.Combine(tempDir, "settings.json");

        try
        {
            var protector = new FakeSecretProtector { IsAvailable = false };
            var store = new SettingsStore(filePath, protector);

            var ex = Assert.Throws<SettingsValidationException>(() =>
                store.Save(AppSettings.Default, newApiKey: "sk-must-not-save-plain"));
            Assert.Equal("ENCRYPTION_UNAVAILABLE", ex.Code);
            Assert.False(File.Exists(filePath));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void SettingsStore_RecoversGracefullyFromCorruptJsonAndClearsApiKeyExplicitly()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"screenlingo-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string filePath = Path.Combine(tempDir, "settings.json");

        try
        {
            File.WriteAllText(filePath, "{ not valid json");
            var protector = new FakeSecretProtector();
            var store = new SettingsStore(filePath, protector);

            Assert.NotNull(store.LastLoadWarning);
            Assert.Equal(AppSettings.Default.Provider, store.GetCurrent().Settings.Provider);

            store.Save(AppSettings.Default, newApiKey: "sk-temp");
            Assert.True(store.GetCurrent().HasStoredApiKey);

            store.Save(AppSettings.Default, clearApiKey: true);
            Assert.False(store.GetCurrent().HasStoredApiKey);
            Assert.Equal(string.Empty, store.GetCurrent().ApiKey);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void SettingsValidator_RejectsDuplicateHotkeysAndRemoteManualProxy()
    {
        Assert.Throws<SettingsValidationException>(() => SettingsValidator.ValidateStrict(
            AppSettings.Default with
            {
                FullscreenHotkey = "Alt+Shift+S",
                CaptureHotkey = "alt+shift+s"
            }));

        Assert.Throws<SettingsValidationException>(() => SettingsValidator.ValidateStrict(
            AppSettings.Default with
            {
                NetworkMode = NetworkMode.Manual,
                ProxyUrl = "http://proxy.evil.example:8080"
            }));

        var valid = SettingsValidator.ValidateStrict(
            AppSettings.Default with
            {
                NetworkMode = NetworkMode.Manual,
                ProxyUrl = "socks5://127.0.0.1:10808"
            });
        Assert.Equal("socks5://127.0.0.1:10808", valid.ProxyUrl);
    }

    [Theory]
    [InlineData("Alt+Shift+A", "Alt+Shift+A", HotkeyModifiers.Alt | HotkeyModifiers.Shift, (uint)'A')]
    [InlineData("ctrl + alt + f2", "Ctrl+Alt+F2", HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x71u)]
    [InlineData("F4", "F4", HotkeyModifiers.None, 0x73u)]
    public void HotkeyGesture_ParsesCanonicalForms(string raw, string expectedCanonical, HotkeyModifiers expectedMods, uint expectedVk)
    {
        Assert.True(HotkeyGesture.TryParse(raw, out var gesture, out string? error), error);
        Assert.Equal(expectedCanonical, gesture.ToCanonicalString());
        Assert.Equal(expectedMods, gesture.Modifiers);
        Assert.Equal(expectedVk, gesture.VirtualKey);
    }

    [Theory]
    [InlineData("A")] // Non-function key without modifier
    [InlineData("Ctrl+Alt")] // Missing main key
    [InlineData("Ctrl+A+B")] // Two main keys
    [InlineData("Ctrl+UnknownKey")]
    public void HotkeyGesture_RejectsInvalidInputs(string raw)
    {
        Assert.False(HotkeyGesture.TryParse(raw, out _, out _));
    }

    [Fact]
    public void ShellIntegrationPlan_GeneratesOnlyHkcuDesktopAndFolderVerbs()
    {
        var entries = ShellIntegrationPlan.BuildInstallEntries(@"C:\Tools\ScreenLingo\ScreenLingo.exe");

        Assert.Equal(6, entries.Count); // 2 roots x 3 actions (fullscreen, capture, clipboard)
        Assert.All(entries, e =>
        {
            Assert.StartsWith(@"Software\Classes\", e.SubKeyPath);
            Assert.DoesNotContain("HKLM", e.SubKeyPath, StringComparison.OrdinalIgnoreCase);
            Assert.StartsWith("\"C:\\Tools\\ScreenLingo\\ScreenLingo.exe\" --quick-action=", e.CommandValue);
            Assert.Equal("\"C:\\Tools\\ScreenLingo\\ScreenLingo.exe\",0", e.IconValue);
        });

        Assert.Equal(6, ShellIntegrationPlan.BuildRemoveKeyPaths().Count);
        Assert.Throws<ArgumentException>(() => ShellIntegrationPlan.BuildInstallEntries("C:\\bad\"path\\app.exe"));
    }

    [Fact]
    public void QuickActionParser_ParsesAllSupportedFlags()
    {
        Assert.Equal(QuickActionKind.Fullscreen, QuickActionParser.Parse(["--quick-action=fullscreen"]));
        Assert.Equal(QuickActionKind.Capture, QuickActionParser.Parse(["--foo", "--quick-action=capture"]));
        Assert.Equal(QuickActionKind.Selection, QuickActionParser.Parse(["--quick-action=SELECTION"]));
        Assert.Equal(QuickActionKind.Clipboard, QuickActionParser.Parse(["--quick-action=clipboard"]));
        Assert.Equal(QuickActionKind.None, QuickActionParser.Parse(["--unknown"]));
    }

    [Fact]
    public void WorkflowCoordinator_CancelsPreviousLeaseAndInvalidatesRevision()
    {
        using var coordinator = new WorkflowCoordinator();
        var lease1 = coordinator.BeginNew();
        Assert.True(coordinator.IsCurrent(lease1));
        Assert.False(lease1.Token.IsCancellationRequested);

        var lease2 = coordinator.BeginNew();
        Assert.False(coordinator.IsCurrent(lease1));
        Assert.True(lease1.Token.IsCancellationRequested);
        Assert.True(coordinator.IsCurrent(lease2));

        coordinator.CancelCurrent();
        Assert.False(coordinator.IsCurrent(lease2));
        Assert.True(lease2.Token.IsCancellationRequested);
    }
}
