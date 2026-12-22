using System.Net;
using System.Text;
using System.Text.Json;

namespace ScreenLingo.Core.Translation;

public static class HttpResponseReader
{
    public const int MaxResponseBytes = 2 * 1024 * 1024;
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    public static async Task<string> ReadBoundedStringAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken,
        int maxBytes = MaxResponseBytes)
    {
        long? advertised = response.Content.Headers.ContentLength;
        if (advertised.HasValue && advertised.Value > maxBytes)
        {
            throw new TranslationException("服务返回的内容过大，已拒绝处理。", "RESPONSE_TOO_LARGE");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int total = 0;

        while (true)
        {
            int read = await stream.ReadAsync(chunk.AsMemory(0, chunk.Length), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > maxBytes)
            {
                throw new TranslationException("服务返回的内容过大，已拒绝处理。", "RESPONSE_TOO_LARGE");
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    public static void EnsureNoRedirectAndSuccess(HttpResponseMessage response, string serviceName, string bodyText)
    {
        int status = (int)response.StatusCode;
        if (status is >= 300 and < 400)
        {
            throw new TranslationException($"{serviceName}返回了重定向（HTTP {status}），出于安全策略未自动跟随。", "REDIRECT_BLOCKED", status);
        }

        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string detail = ExtractErrorDetail(bodyText);
        string message = status switch
        {
            401 => $"{serviceName}拒绝了请求，请检查 API Key。",
            403 => $"{serviceName}拒绝访问，请检查账号权限或服务配置。",
            404 => $"{serviceName}地址或模型不存在，请检查端点和模型名称。",
            429 => $"{serviceName}请求过于频繁，请稍后重试。",
            >= 500 => $"{serviceName}暂时不可用（HTTP {status}）。",
            _ => $"{serviceName}请求失败（HTTP {status}）。"
        };

        if (!string.IsNullOrEmpty(detail))
        {
            message += $" 服务返回：{detail}";
        }

        throw new TranslationException(message, "HTTP_ERROR", status);
    }

    public static string ExtractErrorDetail(string bodyText)
    {
        if (string.IsNullOrWhiteSpace(bodyText))
        {
            return string.Empty;
        }

        try
        {
            using var doc = JsonDocument.Parse(bodyText);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("error", out var err))
                {
                    if (err.ValueKind == JsonValueKind.String)
                    {
                        return Compact(err.GetString());
                    }

                    if (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var errMsg) && errMsg.ValueKind == JsonValueKind.String)
                    {
                        return Compact(errMsg.GetString());
                    }
                }

                if (root.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String)
                {
                    return Compact(msg.GetString());
                }

                if (root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                {
                    return Compact(detail.GetString());
                }
            }
        }
        catch (JsonException)
        {
            // Fall through to plain-text excerpt.
        }

        return Compact(bodyText);
    }

    private static string Compact(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string singleLine = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return singleLine.Length <= 320 ? singleLine : singleLine[..320];
    }

    public static async Task<HttpResponseMessage> SendWithTimeoutAsync(
        HttpClient client,
        HttpRequestMessage request,
        TimeSpan timeout,
        string serviceName,
        CancellationToken externalToken)
    {
        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(externalToken, timeoutCts.Token);

        try
        {
            return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (externalToken.IsCancellationRequested)
        {
            throw new TranslationException("请求已取消。", "ABORTED", innerException: ex);
        }
        catch (OperationCanceledException ex) when (timeoutCts.IsCancellationRequested)
        {
            throw new TranslationException($"{serviceName}请求超时，请检查网络或代理设置。", "TIMEOUT", innerException: ex);
        }
        catch (HttpRequestException ex)
        {
            throw new TranslationException($"无法连接{serviceName}，请检查网络、代理或服务地址。", "NETWORK_ERROR", innerException: ex);
        }
    }
}
