using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Translation;

public sealed class TranslationRouter
{
    private readonly BingTranslationProvider _bing;
    private readonly GoogleTranslationProvider _google;
    private readonly OpenAICompatibleProvider _openAI;

    public TranslationRouter(
        BingTranslationProvider bing,
        GoogleTranslationProvider google,
        OpenAICompatibleProvider openAI)
    {
        _bing = bing ?? throw new ArgumentNullException(nameof(bing));
        _google = google ?? throw new ArgumentNullException(nameof(google));
        _openAI = openAI ?? throw new ArgumentNullException(nameof(openAI));
    }

    public ITranslationProvider GetProvider(TranslationProviderKind kind) => kind switch
    {
        TranslationProviderKind.Bing => _bing,
        TranslationProviderKind.Google => _google,
        TranslationProviderKind.OpenAI => _openAI,
        _ => throw new TranslationException($"不支持的翻译服务：{kind}", "UNSUPPORTED_PROVIDER")
    };

    public OpenAICompatibleProvider OpenAIProvider => _openAI;

    public Task<string> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken = default)
    {
        var provider = GetProvider(request.Settings.Provider);
        return provider.TranslateAsync(request, cancellationToken);
    }
}
