using System.Text.Json;
using System.Text.Json.Serialization;
using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Settings;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly string _filePath;
    private readonly ISecretProtector _secretProtector;
    private readonly object _gate = new();

    private AppSettings _settings = AppSettings.Default;
    private string _apiKey = string.Empty;
    private string _encryptedApiKey = string.Empty;

    public SettingsStore(string filePath, ISecretProtector secretProtector)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("设置文件路径不能为空。", nameof(filePath));
        }

        _filePath = filePath;
        _secretProtector = secretProtector ?? throw new ArgumentNullException(nameof(secretProtector));
        Load();
    }

    public string? LastLoadWarning { get; private set; }

    public ResolvedAppSettings GetCurrent()
    {
        lock (_gate)
        {
            return new ResolvedAppSettings(_settings, _apiKey, !string.IsNullOrEmpty(_apiKey) || !string.IsNullOrEmpty(_encryptedApiKey));
        }
    }

    public void Load()
    {
        lock (_gate)
        {
            _settings = AppSettings.Default;
            _apiKey = string.Empty;
            _encryptedApiKey = string.Empty;
            LastLoadWarning = null;

            if (!File.Exists(_filePath))
            {
                return;
            }

            try
            {
                string json = File.ReadAllText(_filePath);
                var persisted = JsonSerializer.Deserialize<PersistedSettingsDocument>(json, JsonOptions);
                if (persisted is null)
                {
                    LastLoadWarning = "设置文件为空，已恢复默认设置。";
                    return;
                }

                _settings = SettingsValidator.SanitizeLoaded(persisted.ToAppSettings());

                if (!string.IsNullOrWhiteSpace(persisted.ApiKeyEncrypted))
                {
                    _encryptedApiKey = persisted.ApiKeyEncrypted.Trim();
                    if (_secretProtector.IsAvailable)
                    {
                        try
                        {
                            _apiKey = SettingsValidator.NormalizeApiKey(_secretProtector.Unprotect(_encryptedApiKey));
                        }
                        catch (Exception)
                        {
                            LastLoadWarning = "无法解密已保存的 API Key，请重新填写。";
                        }
                    }
                    else
                    {
                        LastLoadWarning = "系统安全存储不可用，无法解密 API Key。";
                    }
                }
            }
            catch (Exception)
            {
                LastLoadWarning = "设置文件损坏或无法读取，已使用默认设置。";
                _settings = AppSettings.Default;
            }
        }
    }

    public ResolvedAppSettings Save(AppSettings candidate, string? newApiKey = null, bool clearApiKey = false)
    {
        var validated = SettingsValidator.ValidateStrict(candidate);

        lock (_gate)
        {
            bool originChanged = !string.Equals(
                GetOrigin(_settings.OpenAIEndpoint),
                GetOrigin(validated.OpenAIEndpoint),
                StringComparison.OrdinalIgnoreCase);

            string nextPlainKey = _apiKey;
            string nextEncryptedKey = _encryptedApiKey;

            if (clearApiKey)
            {
                nextPlainKey = string.Empty;
                nextEncryptedKey = string.Empty;
            }
            else if (newApiKey is not null)
            {
                string normalizedKey = SettingsValidator.NormalizeApiKey(newApiKey);
                if (string.IsNullOrEmpty(normalizedKey))
                {
                    nextPlainKey = string.Empty;
                    nextEncryptedKey = string.Empty;
                }
                else
                {
                    if (!_secretProtector.IsAvailable)
                    {
                        throw new SettingsValidationException("Windows 安全存储当前不可用，拒绝以明文保存 API Key。", "ENCRYPTION_UNAVAILABLE");
                    }

                    nextEncryptedKey = _secretProtector.Protect(normalizedKey);
                    nextPlainKey = normalizedKey;
                }
            }
            else if (originChanged)
            {
                // Automatically clear stored secret when switching OpenAI endpoint origin so credentials are never leaked to another host.
                nextPlainKey = string.Empty;
                nextEncryptedKey = string.Empty;
            }

            var doc = PersistedSettingsDocument.FromAppSettings(validated, nextEncryptedKey);
            WriteAtomically(_filePath, JsonSerializer.Serialize(doc, JsonOptions) + Environment.NewLine);

            _settings = validated;
            _apiKey = nextPlainKey;
            _encryptedApiKey = nextEncryptedKey;
            return new ResolvedAppSettings(_settings, _apiKey, !string.IsNullOrEmpty(_apiKey) || !string.IsNullOrEmpty(_encryptedApiKey));
        }
    }

    private static string GetOrigin(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? uri.GetLeftPart(UriPartial.Authority)
            : string.Empty;
    }

    private static void WriteAtomically(string targetPath, string content)
    {
        string? directory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = $"{targetPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tempPath, content);
            File.Move(tempPath, targetPath, overwrite: true);
        }
        catch (Exception ex)
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Preserve original write failure.
            }

            throw new SettingsValidationException("设置保存失败，原设置文件未更改。", "WRITE_FAILED", ex);
        }
    }

    private sealed class PersistedSettingsDocument
    {
        public TranslationProviderKind Provider { get; set; } = AppSettings.Default.Provider;
        public NetworkMode NetworkMode { get; set; } = AppSettings.Default.NetworkMode;
        public string ProxyUrl { get; set; } = AppSettings.DefaultProxyUrl;
        public string OpenAIEndpoint { get; set; } = AppSettings.DefaultOpenAIEndpoint;
        public string OpenAIModel { get; set; } = AppSettings.DefaultOpenAIModel;
        public string OcrLanguage { get; set; } = AppSettings.DefaultOcrLanguage;
        public string TargetLanguage { get; set; } = AppSettings.DefaultTargetLanguage;
        public string FullscreenHotkey { get; set; } = AppSettings.DefaultFullscreenHotkey;
        public string CaptureHotkey { get; set; } = AppSettings.DefaultCaptureHotkey;
        public string SelectionHotkey { get; set; } = AppSettings.DefaultSelectionHotkey;
        public string ClipboardHotkey { get; set; } = AppSettings.DefaultClipboardHotkey;
        public bool ShellIntegrationEnabled { get; set; } = true;
        public AppThemeMode Theme { get; set; } = AppThemeMode.System;
        public string? ApiKeyEncrypted { get; set; }

        public AppSettings ToAppSettings() => new()
        {
            Provider = Provider,
            NetworkMode = NetworkMode,
            ProxyUrl = ProxyUrl,
            OpenAIEndpoint = OpenAIEndpoint,
            OpenAIModel = OpenAIModel,
            OcrLanguage = OcrLanguage,
            TargetLanguage = TargetLanguage,
            FullscreenHotkey = FullscreenHotkey,
            CaptureHotkey = CaptureHotkey,
            SelectionHotkey = SelectionHotkey,
            ClipboardHotkey = ClipboardHotkey,
            ShellIntegrationEnabled = ShellIntegrationEnabled,
            Theme = Theme
        };

        public static PersistedSettingsDocument FromAppSettings(AppSettings s, string encryptedKey) => new()
        {
            Provider = s.Provider,
            NetworkMode = s.NetworkMode,
            ProxyUrl = s.ProxyUrl,
            OpenAIEndpoint = s.OpenAIEndpoint,
            OpenAIModel = s.OpenAIModel,
            OcrLanguage = s.OcrLanguage,
            TargetLanguage = s.TargetLanguage,
            FullscreenHotkey = s.FullscreenHotkey,
            CaptureHotkey = s.CaptureHotkey,
            SelectionHotkey = s.SelectionHotkey,
            ClipboardHotkey = s.ClipboardHotkey,
            ShellIntegrationEnabled = s.ShellIntegrationEnabled,
            Theme = s.Theme,
            ApiKeyEncrypted = string.IsNullOrEmpty(encryptedKey) ? null : encryptedKey
        };
    }
}
