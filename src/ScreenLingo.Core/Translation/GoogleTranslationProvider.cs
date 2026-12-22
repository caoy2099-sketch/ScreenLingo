using System.Text;
using System.Text.Json;
using ScreenLingo.Core.Models;

namespace ScreenLingo.Core.Translation;

public sealed class GoogleTranslationProvider : ITranslationProvider
{
    public const string Endpoint = "https://translate.googleapis.com/translate_a/single";
    private const int ChunkSize = 3_800;

    private readonly Func<AppSettings, HttpClient> _clientFactory;

    public GoogleTranslationProvider(Func<AppSettings, HttpClient> clientFactory)
    {
        _clientFactory = clientFactory ?? throw new ArgumentNullException(nameof(clientFactory));
    }

    public TranslationProviderKind Kind => TranslationProviderKind.Google;
    public string DisplayName => "Google 翻译";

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
        string source = string.IsNullOrWhiteSpace(request.SourceLanguage) ? "auto" : request.SourceLanguage.Trim();

        var chunks = TextChunker.Split(request.Text, ChunkSize);
        var builder = new StringBuilder();

        foreach (string chunk in chunks)
        {
            var remaining = deadline - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                throw new TranslationException("Google 翻译请求超时，请检查网络或代理设置。", "TIMEOUT");
            }

            string url = $"{Endpoint}?client=gtx&sl={Uri.EscapeDataString(source)}&tl={Uri.EscapeDataString(target.GoogleCode)}&dt=t";
            using var msg = new HttpRequestMessage(HttpMethod.Post, url);
            msg.Headers.TryAddWithoutValidation("Accept", "application/json");
            msg.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["q"] = chunk
            });

            using var response = await HttpResponseReader.SendWithTimeoutAsync(client, msg, remaining, DisplayName, cancellationToken).ConfigureAwait(false);
            string body = await HttpResponseReader.ReadBoundedStringAsync(response, cancellationToken).ConfigureAwait(false);
            HttpResponseReader.EnsureNoRedirectAndSuccess(response, DisplayName, body);

            builder.Append(ParseResponse(body));
        }

        return builder.ToString();
    }

    public static string ParseResponse(string json)
    {
        string cleaned = json.TrimStart();
        if (cleaned.StartsWith(")]}'", StringComparison.Ordinal))
        {
            int idx = cleaned.IndexOf('\n');
            cleaned = idx >= 0 ? cleaned[(idx + 1)..] : cleaned[4..];
        }

        try
        {
            using var doc = JsonDocument.Parse(cleaned);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0 || root[0].ValueKind != JsonValueKind.Array)
            {
                throw new TranslationException("Google 翻译返回了无法识别的数据。", "INVALID_RESPONSE");
            }

            var sb = new StringBuilder();
            foreach (var segment in root[0].EnumerateArray())
            {
                if (segment.ValueKind == JsonValueKind.Array && segment.GetArrayLength() > 0 && segment[0].ValueKind == JsonValueKind.String)
                {
                    sb.Append(segment[0].GetString());
                }
            }

            string result = sb.ToString();
            if (string.IsNullOrWhiteSpace(result))
            {
                throw new TranslationException("Google 翻译没有返回译文。", "EMPTY_RESPONSE");
            }

            return result;
        }
        catch (JsonException ex)
        {
            throw new TranslationException("Google 翻译返回的数据格式不正确。", "INVALID_RESPONSE", innerException: ex);
        }
    }
}
