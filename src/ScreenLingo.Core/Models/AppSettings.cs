namespace ScreenLingo.Core.Models;

public enum TranslationProviderKind
{
    Bing,
    Google,
    OpenAI
}

public enum NetworkMode
{
    System,
    Direct,
    Manual
}

public enum AppThemeMode
{
    System,
    Light,
    Dark
}

public sealed record AppSettings
{
    public const string DefaultOpenAIEndpoint = "http://127.0.0.1:11434/v1";
    public const string DefaultOpenAIModel = "qwen3:1.7b";
    public const string DefaultProxyUrl = "http://127.0.0.1:7890";
    public const string DefaultOcrLanguage = "en-US";
    public const string DefaultTargetLanguage = "zh-Hans";
    public const string DefaultFullscreenHotkey = "Alt+Shift+A";
    public const string DefaultCaptureHotkey = "Alt+Shift+S";
    public const string DefaultSelectionHotkey = "Alt+Shift+X";
    public const string DefaultClipboardHotkey = "Alt+Shift+T";

    public TranslationProviderKind Provider { get; init; } = TranslationProviderKind.Bing;
    public NetworkMode NetworkMode { get; init; } = NetworkMode.System;
    public string ProxyUrl { get; init; } = DefaultProxyUrl;
    public string OpenAIEndpoint { get; init; } = DefaultOpenAIEndpoint;
    public string OpenAIModel { get; init; } = DefaultOpenAIModel;
    public string OcrLanguage { get; init; } = DefaultOcrLanguage;
    public string TargetLanguage { get; init; } = DefaultTargetLanguage;
    public string FullscreenHotkey { get; init; } = DefaultFullscreenHotkey;
    public string CaptureHotkey { get; init; } = DefaultCaptureHotkey;
    public string SelectionHotkey { get; init; } = DefaultSelectionHotkey;
    public string ClipboardHotkey { get; init; } = DefaultClipboardHotkey;
    public bool ShellIntegrationEnabled { get; init; } = true;
    public AppThemeMode Theme { get; init; } = AppThemeMode.System;

    public static AppSettings Default { get; } = new();
}

public sealed record ResolvedAppSettings(AppSettings Settings, string ApiKey, bool HasStoredApiKey);
