namespace ScreenLingo.Core.Models;

public sealed record TranslationRequest(
    string Text,
    string SourceLanguage,
    string TargetLanguage,
    AppSettings Settings,
    string ApiKey = "",
    TimeSpan? Timeout = null);

public sealed record BatchTranslationItem(int Index, string SourceText);

public sealed record BatchTranslationResult(
    IReadOnlyDictionary<int, string> Translations,
    string ProviderLabel);

public static class LanguageCatalog
{
    public sealed record LanguageOption(string Code, string DisplayName, string GoogleCode, string BingCode, string OpenAIName);

    public static IReadOnlyList<LanguageOption> TargetLanguages { get; } =
    [
        new("zh-Hans", "简体中文", "zh-CN", "zh-Hans", "简体中文"),
        new("zh-Hant", "繁體中文", "zh-TW", "zh-Hant", "繁体中文"),
        new("en", "English", "en", "en", "English"),
        new("ja", "日本語", "ja", "ja", "日本語"),
        new("ko", "한국어", "ko", "ko", "한국어")
    ];

    public static LanguageOption ResolveTarget(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return TargetLanguages[0];
        }

        string trimmed = code.Trim();
        foreach (var option in TargetLanguages)
        {
            if (string.Equals(option.Code, trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(option.GoogleCode, trimmed, StringComparison.OrdinalIgnoreCase)
                || string.Equals(option.BingCode, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return option;
            }
        }

        return TargetLanguages[0];
    }

    public static string ProviderDisplayName(TranslationProviderKind provider) => provider switch
    {
        TranslationProviderKind.Bing => "必应翻译",
        TranslationProviderKind.Google => "Google 翻译",
        TranslationProviderKind.OpenAI => "OpenAI 兼容",
        _ => provider.ToString()
    };
}
