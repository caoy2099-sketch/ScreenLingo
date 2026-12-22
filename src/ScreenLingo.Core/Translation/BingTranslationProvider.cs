using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Translation;

public sealed partial class BingTranslationProvider : ITranslationProvider
{
    private const string BrowserUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const string CnOrigin = "https://cn.bing.com";
    private const string GlobalOrigin = "https://www.bing.com";
    private const int ChunkSize = 950;

    private readonly Func<AppSettings, HttpClient> _clientFactory;

    public BingTranslationProvider(Func<AppSettings, HttpClient> clientFactory)
    {
        _clientFactory = clientFactory ?? throw new ArgumentNullException(nameof(clientFactory));
    }

    public TranslationProviderKind Kind => TranslationProviderKind.Bing;
    public string DisplayName => "必应翻译";

    [GeneratedRegex(@"params_AbusePreventionHelper\s*=\s*(\[[^\]]+\])", RegexOptions.Compiled)]
    private static partial Regex AbuseHelperRegex();

    [GeneratedRegex(@"IG:""([A-Za-z0-9]+)""", RegexOptions.Compiled)]
    private static partial Regex IgRegex();

    [GeneratedRegex(@"id=""tta_outGDCont""[^>]+data-iid=""([^""]+)""", RegexOptions.Compiled)]
    private static partial Regex IidRegex();

    public sealed record BingSession(string Origin, string Key, string Token, string Ig, string Iid, string CookieHeader);

    public static BingSession ParseSessionPage(string origin, string html, IEnumerable<string> setCookieHeaders)
    {
        var helperMatch = AbuseHelperRegex().Match(html);
        var igMatch = IgRegex().Match(html);
        var iidMatch = IidRegex().Match(html);

        if (!helperMatch.Success || !igMatch.Success)
        {
            throw new TranslationException("必应翻译页面已变化或需要验证，请稍后重试或切换 Google / OpenAI 兼容服务。", "BING_SESSION_ERROR");
        }

        string key;
        string token;
        try
        {
            using var doc = JsonDocument.Parse(helperMatch.Groups[1].Value);
            var arr = doc.RootElement;
            if (arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() < 2)
            {
                throw new TranslationException("必应翻译会话参数格式无效。", "BING_SESSION_ERROR");
            }

            key = arr[0].ValueKind == JsonValueKind.Number ? arr[0].GetRawText() : (arr[0].GetString() ?? string.Empty);
            token = arr[1].GetString() ?? string.Empty;
        }
        catch (JsonException ex)
        {
            throw new TranslationException("必应翻译会话参数解析失败。", "BING_SESSION_ERROR", innerException: ex);
        }

        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(token))
        {
            throw new TranslationException("必应翻译会话令牌无效，请稍后重试。", "BING_SESSION_ERROR");
        }

        string iid = iidMatch.Success && !string.IsNullOrWhiteSpace(iidMatch.Groups[1].Value)
            ? iidMatch.Groups[1].Value
            : "translator.5028";

        string cookies = string.Join("; ", setCookieHeaders
            .Select(static c => c.Split(';', 2)[0].Trim())
            .Where(static c => !string.IsNullOrEmpty(c)));

        return new BingSession(origin, key, token, igMatch.Groups[1].Value, iid, cookies);
    }

    public async Task<string> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            throw new TranslationException("待翻译文本不能为空。", "INVALID_ARGUMENT");
        }

        if (request.Text.Length > TextChunker.MaxTextLength)
        {
            throw new TranslationException($"待翻译文本过长，最多支持 {TextChunker.MaxTextLength} 个字符。", "INPUT_TOO_LONG");
        }

        var timeout = request.Timeout ?? HttpResponseReader.DefaultTimeout;
        var deadline = DateTimeOffset.UtcNow + timeout;
        var client = _clientFactory(request.Settings);
        var target = LanguageCatalog.ResolveTarget(request.TargetLanguage);

        var session = await BootstrapSessionAsync(client, deadline, cancellationToken).ConfigureAwait(false);
        var chunks = TextChunker.Split(request.Text, ChunkSize);
        var resultBuilder = new StringBuilder();

        for (int i = 0; i < chunks.Count; i++)
        {
            var remaining = RemainingTime(deadline);
            string url = $"{session.Origin}/ttranslatev3?isVertical=1&IG={Uri.EscapeDataString(session.Ig)}&IID={Uri.EscapeDataString($"{session.Iid}.{i + 1}")}";
            using var msg = new HttpRequestMessage(HttpMethod.Post, url);
            msg.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
            msg.Headers.TryAddWithoutValidation("Referer", $"{session.Origin}/translator");
            msg.Headers.TryAddWithoutValidation("Origin", session.Origin);
            if (!string.IsNullOrEmpty(session.CookieHeader))
            {
                msg.Headers.TryAddWithoutValidation("Cookie", session.CookieHeader);
            }

            msg.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["fromLang"] = "auto-detect",
                ["to"] = target.BingCode,
                ["text"] = chunks[i],
                ["key"] = session.Key,
                ["token"] = session.Token
            });

            using var response = await HttpResponseReader.SendWithTimeoutAsync(client, msg, remaining, DisplayName, cancellationToken).ConfigureAwait(false);
            string body = await HttpResponseReader.ReadBoundedStringAsync(response, cancellationToken).ConfigureAwait(false);
            HttpResponseReader.EnsureNoRedirectAndSuccess(response, DisplayName, body);

            resultBuilder.Append(ParseTranslationResponse(body));
        }

        return resultBuilder.ToString();
    }

    public static string ParseTranslationResponse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array
                && root.GetArrayLength() > 0
                && root[0].TryGetProperty("translations", out var translations)
                && translations.ValueKind == JsonValueKind.Array
                && translations.GetArrayLength() > 0
                && translations[0].TryGetProperty("text", out var textProp)
                && textProp.ValueKind == JsonValueKind.String)
            {
                string? translated = textProp.GetString();
                if (!string.IsNullOrWhiteSpace(translated))
                {
                    return translated;
                }
            }
        }
        catch (JsonException ex)
        {
            throw new TranslationException("必应翻译返回的数据格式不正确。", "INVALID_RESPONSE", innerException: ex);
        }

        throw new TranslationException("必应未返回译文，可能需要网页验证或已达到限额，请稍后重试或更换服务。", "EMPTY_RESPONSE");
    }

    private async Task<BingSession> BootstrapSessionAsync(HttpClient client, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        // Only try the two fixed canonical Bing origins before sending any user text; never follow arbitrary redirects.
        try
        {
            return await LoadSessionFromOriginAsync(client, CnOrigin, deadline, cancellationToken).ConfigureAwait(false);
        }
        catch (TranslationException ex) when (ex.Code is "NETWORK_ERROR" or "REDIRECT_BLOCKED")
        {
            return await LoadSessionFromOriginAsync(client, GlobalOrigin, deadline, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<BingSession> LoadSessionFromOriginAsync(HttpClient client, string origin, DateTimeOffset deadline, CancellationToken cancellationToken)
    {
        using var msg = new HttpRequestMessage(HttpMethod.Get, $"{origin}/translator");
        msg.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);

        using var response = await HttpResponseReader.SendWithTimeoutAsync(client, msg, RemainingTime(deadline), DisplayName, cancellationToken).ConfigureAwait(false);
        string html = await HttpResponseReader.ReadBoundedStringAsync(response, cancellationToken).ConfigureAwait(false);
        HttpResponseReader.EnsureNoRedirectAndSuccess(response, DisplayName, html);

        IEnumerable<string> cookies = response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];
        return ParseSessionPage(origin, html, cookies);
    }

    private static TimeSpan RemainingTime(DateTimeOffset deadline)
    {
        var remaining = deadline - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            throw new TranslationException("必应翻译请求超时，请检查当前网络设置。", "TIMEOUT");
        }

        return remaining;
    }
}
