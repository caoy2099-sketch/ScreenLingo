using System.Text.RegularExpressions;
using ScreenLingo.Core.Models;
using ScreenLingo.Core.System;
using ScreenLingo.Core.Translation;

namespace ScreenLingo.Core.Settings;

public sealed class SettingsValidationException : Exception
{
    public string Code { get; }

    public SettingsValidationException(string message, string code = "INVALID_SETTING", Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
    }
}

public static partial class SettingsValidator
{
    public const int MaxApiKeyLength = 8_192;
    public const int MaxModelLength = 200;

    [GeneratedRegex(@"^[A-Za-z]{2,3}(?:-[A-Za-z0-9]{2,8})*$")]
    private static partial Regex Bcp47Regex();

    public static string NormalizeProxyUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new SettingsValidationException("代理地址不能为空，例如 http://127.0.0.1:7890 或 socks5://127.0.0.1:10808。");
        }

        string trimmed = value.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && !string.Equals(uri.Scheme, "socks5", StringComparison.OrdinalIgnoreCase))
            || string.IsNullOrWhiteSpace(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.Port is <= 0 or > 65535
            || (!string.IsNullOrEmpty(uri.AbsolutePath) && uri.AbsolutePath != "/")
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new SettingsValidationException("代理须为不含账号信息的 HTTP 或 SOCKS5 地址并指定端口，例如 http://127.0.0.1:7890。");
        }

        if (!OpenAICompatibleProvider.IsLoopbackHost(uri.Host))
        {
            throw new SettingsValidationException("出于安全边界限制，手动代理仅支持本机回环地址（127.0.0.1 / localhost / [::1]）。");
        }

        return $"{uri.Scheme.ToLowerInvariant()}://{uri.Authority}";
    }

    public static string NormalizeEndpointBase(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new SettingsValidationException("服务地址不能为空。");
        }

        string trimmed = value.Trim();
        try
        {
            // Reuse exact endpoint security checks (HTTPS for remote, HTTP loopback-only, no userinfo).
            _ = OpenAICompatibleProvider.NormalizeChatCompletionsEndpoint(trimmed);
            var uri = new Uri(trimmed);
            var builder = new UriBuilder(uri) { Fragment = string.Empty };
            string normalized = builder.Uri.ToString();
            return trimmed.EndsWith('/') ? normalized : normalized.TrimEnd('/');
        }
        catch (TranslationException ex)
        {
            throw new SettingsValidationException(ex.Message, "INVALID_ENDPOINT", ex);
        }
    }

    public static string NormalizeModel(string? value)
    {
        string trimmed = (value ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxModelLength || trimmed.Contains('\r') || trimmed.Contains('\n'))
        {
            throw new SettingsValidationException($"模型名称必须是不超过 {MaxModelLength} 个字符的单行文本。");
        }

        return trimmed;
    }

    public static string NormalizeOcrLanguage(string? value)
    {
        string trimmed = (value ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed) || string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase))
        {
            return "auto";
        }

        if (trimmed.Length > 32 || !Bcp47Regex().IsMatch(trimmed))
        {
            throw new SettingsValidationException("OCR 语言标识格式无效（例如 en-US、ja、zh-Hans-CN 或 auto）。");
        }

        return trimmed;
    }

    public static string NormalizeTargetLanguage(string? value)
    {
        return LanguageCatalog.ResolveTarget(value).Code;
    }

    public static string NormalizeApiKey(string? value)
    {
        string trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length > MaxApiKeyLength || trimmed.Contains('\r') || trimmed.Contains('\n'))
        {
            throw new SettingsValidationException($"API Key 必须是不超过 {MaxApiKeyLength} 个字符的单行文本。", "INVALID_API_KEY");
        }

        return trimmed;
    }

    public static AppSettings ValidateStrict(AppSettings candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        string proxyUrl = candidate.NetworkMode == NetworkMode.Manual
            ? NormalizeProxyUrl(candidate.ProxyUrl)
            : TryNormalizeProxyOrDefault(candidate.ProxyUrl);

        string endpoint = candidate.Provider == TranslationProviderKind.OpenAI
            ? NormalizeEndpointBase(candidate.OpenAIEndpoint)
            : TryNormalizeEndpointOrDefault(candidate.OpenAIEndpoint);

        string model = candidate.Provider == TranslationProviderKind.OpenAI
            ? NormalizeModel(candidate.OpenAIModel)
            : (string.IsNullOrWhiteSpace(candidate.OpenAIModel) ? AppSettings.DefaultOpenAIModel : NormalizeModel(candidate.OpenAIModel));

        string ocrLanguage = NormalizeOcrLanguage(candidate.OcrLanguage);
        string targetLanguage = NormalizeTargetLanguage(candidate.TargetLanguage);

        string fullscreenHotkey = ValidateOptionalHotkey(candidate.FullscreenHotkey, "全屏屏幕翻译快捷键");
        string captureHotkey = ValidateOptionalHotkey(candidate.CaptureHotkey, "框选截屏翻译快捷键");
        string selectionHotkey = ValidateOptionalHotkey(candidate.SelectionHotkey, "选中文本翻译快捷键");
        string clipboardHotkey = ValidateOptionalHotkey(candidate.ClipboardHotkey, "剪贴板翻译快捷键");

        EnsureNoDuplicateHotkeys(
            ("全屏屏幕翻译", fullscreenHotkey),
            ("框选截屏翻译", captureHotkey),
            ("选中文本翻译", selectionHotkey),
            ("剪贴板翻译", clipboardHotkey));

        return candidate with
        {
            ProxyUrl = proxyUrl,
            OpenAIEndpoint = endpoint,
            OpenAIModel = model,
            OcrLanguage = ocrLanguage,
            TargetLanguage = targetLanguage,
            FullscreenHotkey = fullscreenHotkey,
            CaptureHotkey = captureHotkey,
            SelectionHotkey = selectionHotkey,
            ClipboardHotkey = clipboardHotkey
        };
    }

    public static AppSettings SanitizeLoaded(AppSettings? loaded)
    {
        if (loaded is null)
        {
            return AppSettings.Default;
        }

        string fullscreen = TryNormalizeHotkeyOrFallback(loaded.FullscreenHotkey, AppSettings.DefaultFullscreenHotkey);
        string capture = TryNormalizeHotkeyOrFallback(loaded.CaptureHotkey, AppSettings.DefaultCaptureHotkey);
        string selection = TryNormalizeHotkeyOrFallback(loaded.SelectionHotkey, AppSettings.DefaultSelectionHotkey);
        string clipboard = TryNormalizeHotkeyOrFallback(loaded.ClipboardHotkey, AppSettings.DefaultClipboardHotkey);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        fullscreen = DeduplicateOrClear(fullscreen, seen);
        capture = DeduplicateOrClear(capture, seen);
        selection = DeduplicateOrClear(selection, seen);
        clipboard = DeduplicateOrClear(clipboard, seen);

        return new AppSettings
        {
            Provider = Enum.IsDefined(loaded.Provider) ? loaded.Provider : AppSettings.Default.Provider,
            NetworkMode = Enum.IsDefined(loaded.NetworkMode) ? loaded.NetworkMode : AppSettings.Default.NetworkMode,
            ProxyUrl = TryNormalizeProxyOrDefault(loaded.ProxyUrl),
            OpenAIEndpoint = TryNormalizeEndpointOrDefault(loaded.OpenAIEndpoint),
            OpenAIModel = TryNormalizeModelOrDefault(loaded.OpenAIModel),
            OcrLanguage = TryNormalizeOcrLanguageOrDefault(loaded.OcrLanguage),
            TargetLanguage = NormalizeTargetLanguage(loaded.TargetLanguage),
            FullscreenHotkey = fullscreen,
            CaptureHotkey = capture,
            SelectionHotkey = selection,
            ClipboardHotkey = clipboard,
            ShellIntegrationEnabled = loaded.ShellIntegrationEnabled,
            Theme = Enum.IsDefined(loaded.Theme) ? loaded.Theme : AppSettings.Default.Theme
        };
    }

    private static string ValidateOptionalHotkey(string? raw, string label)
    {
        string trimmed = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return string.Empty;
        }

        if (!HotkeyGesture.TryParse(trimmed, out var gesture, out string? error))
        {
            throw new SettingsValidationException($"{label}无效：{error}");
        }

        return gesture.ToCanonicalString();
    }

    private static void EnsureNoDuplicateHotkeys(params (string Label, string Hotkey)[] entries)
    {
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (label, hotkey) in entries)
        {
            if (string.IsNullOrEmpty(hotkey))
            {
                continue;
            }

            if (seen.TryGetValue(hotkey, out string? existingLabel))
            {
                throw new SettingsValidationException($"“{existingLabel}”与“{label}”不能使用相同的快捷键（{hotkey}）。");
            }

            seen[hotkey] = label;
        }
    }

    private static string TryNormalizeHotkeyOrFallback(string? raw, string fallback)
    {
        if (raw is null)
        {
            return fallback;
        }

        string trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        return HotkeyGesture.TryParse(trimmed, out var gesture, out _) ? gesture.ToCanonicalString() : fallback;
    }

    private static string DeduplicateOrClear(string hotkey, HashSet<string> seen)
    {
        if (string.IsNullOrEmpty(hotkey))
        {
            return string.Empty;
        }

        return seen.Add(hotkey) ? hotkey : string.Empty;
    }

    private static string TryNormalizeProxyOrDefault(string? value)
    {
        try { return NormalizeProxyUrl(value); } catch { return AppSettings.DefaultProxyUrl; }
    }

    private static string TryNormalizeEndpointOrDefault(string? value)
    {
        try { return NormalizeEndpointBase(value); } catch { return AppSettings.DefaultOpenAIEndpoint; }
    }

    private static string TryNormalizeModelOrDefault(string? value)
    {
        try { return NormalizeModel(value); } catch { return AppSettings.DefaultOpenAIModel; }
    }

    private static string TryNormalizeOcrLanguageOrDefault(string? value)
    {
        try { return NormalizeOcrLanguage(value); } catch { return AppSettings.DefaultOcrLanguage; }
    }
}
