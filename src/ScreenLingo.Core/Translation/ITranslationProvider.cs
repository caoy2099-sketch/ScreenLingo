using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Translation;

public interface ITranslationProvider
{
    TranslationProviderKind Kind { get; }
    string DisplayName { get; }
    Task<string> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken = default);
}
