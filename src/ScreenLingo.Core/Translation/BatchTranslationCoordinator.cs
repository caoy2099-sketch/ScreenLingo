using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Translation;

/// <summary>
/// Efficiently translates multiple OCR text blocks in minimal batched HTTP calls with deterministic alignment and fallback.
/// </summary>
public sealed class BatchTranslationCoordinator
{
    private const int BingBatchCharBudget = 820;
    private const int GoogleBatchCharBudget = 3_200;
    private const int OpenAIBatchCharBudget = 5_000;
    private const int MaxBatchItems = 24;
    private const int MaxFallbackConcurrency = 3;

    private readonly TranslationRouter _router;

    public BatchTranslationCoordinator(TranslationRouter router)
    {
        _router = router ?? throw new ArgumentNullException(nameof(router));
    }

    public async Task<BatchTranslationResult> TranslateBlocksAsync(
        IReadOnlyList<BatchTranslationItem> items,
        AppSettings settings,
        string apiKey,
        string targetLanguage,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(settings);

        string providerLabel = LanguageCatalog.ProviderDisplayName(settings.Provider);
        if (items.Count == 0)
        {
            return new BatchTranslationResult(new Dictionary<int, string>(), providerLabel);
        }

        if (items.Count == 1)
        {
            string translated = await _router.TranslateAsync(
                new TranslationRequest(items[0].SourceText, "auto", targetLanguage, settings, apiKey, timeout),
                cancellationToken).ConfigureAwait(false);
            return new BatchTranslationResult(new Dictionary<int, string> { [items[0].Index] = translated.Trim() }, providerLabel);
        }

        int charBudget = settings.Provider switch
        {
            TranslationProviderKind.Bing => BingBatchCharBudget,
            TranslationProviderKind.Google => GoogleBatchCharBudget,
            TranslationProviderKind.OpenAI => OpenAIBatchCharBudget,
            _ => BingBatchCharBudget
        };

        var groups = PartitionItems(items, charBudget, MaxBatchItems);
        var output = new Dictionary<int, string>(items.Count);

        foreach (var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (settings.Provider == TranslationProviderKind.OpenAI)
            {
                var jsonResult = await _router.OpenAIProvider.TryTranslateBatchJsonAsync(
                    group, settings, apiKey, targetLanguage, timeout, cancellationToken).ConfigureAwait(false);
                if (jsonResult is not null)
                {
                    foreach (var pair in jsonResult)
                    {
                        output[pair.Key] = pair.Value;
                    }

                    continue;
                }
            }
            else
            {
                var lineResult = await TryTranslateNewlineBatchAsync(group, settings, apiKey, targetLanguage, timeout, cancellationToken)
                    .ConfigureAwait(false);
                if (lineResult is not null)
                {
                    foreach (var pair in lineResult)
                    {
                        output[pair.Key] = pair.Value;
                    }

                    continue;
                }
            }

            // Graceful bounded-concurrency fallback if the provider altered line counts or JSON shape.
            await TranslateIndividuallyAsync(group, settings, apiKey, targetLanguage, timeout, output, cancellationToken)
                .ConfigureAwait(false);
        }

        return new BatchTranslationResult(output, providerLabel);
    }

    private async Task<Dictionary<int, string>?> TryTranslateNewlineBatchAsync(
        IReadOnlyList<BatchTranslationItem> group,
        AppSettings settings,
        string apiKey,
        string targetLanguage,
        TimeSpan? timeout,
        CancellationToken cancellationToken)
    {
        // Only use newline-delimited batching when each block can be safely represented on a single line.
        var singleLines = new string[group.Count];
        for (int i = 0; i < group.Count; i++)
        {
            singleLines[i] = CollapseNewlines(group[i].SourceText);
        }

        string payload = string.Join('\n', singleLines);
        string raw = await _router.TranslateAsync(
            new TranslationRequest(payload, "auto", targetLanguage, settings, apiKey, timeout),
            cancellationToken).ConfigureAwait(false);

        string[] translatedLines = raw.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        if (translatedLines.Length != group.Count)
        {
            return null;
        }

        var map = new Dictionary<int, string>(group.Count);
        for (int i = 0; i < group.Count; i++)
        {
            string line = translatedLines[i].Trim();
            if (string.IsNullOrEmpty(line))
            {
                return null;
            }

            map[group[i].Index] = line;
        }

        return map;
    }

    private async Task TranslateIndividuallyAsync(
        IReadOnlyList<BatchTranslationItem> group,
        AppSettings settings,
        string apiKey,
        string targetLanguage,
        TimeSpan? timeout,
        Dictionary<int, string> output,
        CancellationToken cancellationToken)
    {
        using var gate = new SemaphoreSlim(MaxFallbackConcurrency, MaxFallbackConcurrency);
        var lockObj = new object();

        var tasks = group.Select(async item =>
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                string translated = await _router.TranslateAsync(
                    new TranslationRequest(item.SourceText, "auto", targetLanguage, settings, apiKey, timeout),
                    cancellationToken).ConfigureAwait(false);
                lock (lockObj)
                {
                    output[item.Index] = translated.Trim();
                }
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    public static IReadOnlyList<IReadOnlyList<BatchTranslationItem>> PartitionItems(
        IReadOnlyList<BatchTranslationItem> items,
        int charBudget,
        int maxItemsPerBatch)
    {
        var batches = new List<IReadOnlyList<BatchTranslationItem>>();
        var current = new List<BatchTranslationItem>();
        int currentChars = 0;

        foreach (var item in items)
        {
            int itemLen = item.SourceText.Length + 2;
            if (current.Count > 0 && (currentChars + itemLen > charBudget || current.Count >= maxItemsPerBatch))
            {
                batches.Add(current);
                current = new List<BatchTranslationItem>();
                currentChars = 0;
            }

            current.Add(item);
            currentChars += itemLen;
        }

        if (current.Count > 0)
        {
            batches.Add(current);
        }

        return batches;
    }

    private static string CollapseNewlines(string text)
    {
        return string.Join(' ', text
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }
}
