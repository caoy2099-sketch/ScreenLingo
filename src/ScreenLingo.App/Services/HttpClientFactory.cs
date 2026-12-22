using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using ScreenLingo.Core.Models;
using ScreenLingo.Core.Translation;

namespace ScreenLingo.App.Services;

/// <summary>
/// Streamlined HTTP client factory supporting System proxy (default), Direct, and Manual loopback HTTP/SOCKS5 proxy.
/// Always disables automatic redirects and bypasses proxies for loopback targets.
/// </summary>
internal sealed class AppHttpClientFactory : IDisposable
{
    private readonly ConcurrentDictionary<string, HttpClient> _clients = new(StringComparer.Ordinal);
    private bool _disposed;

    public HttpClient GetClient(AppSettings settings, Uri? targetUri = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        bool isLoopback = targetUri is not null && OpenAICompatibleProvider.IsLoopbackHost(targetUri.Host);
        string key = isLoopback || settings.NetworkMode == NetworkMode.Direct
            ? "direct"
            : settings.NetworkMode == NetworkMode.Manual
                ? $"manual:{settings.ProxyUrl}"
                : "system";

        return _clients.GetOrAdd(key, CreateClient);
    }

    private static HttpClient CreateClient(string key)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(3),
            ConnectTimeout = TimeSpan.FromSeconds(12)
        };

        if (key == "direct")
        {
            handler.UseProxy = false;
        }
        else if (key.StartsWith("manual:", StringComparison.Ordinal))
        {
            string proxyUrl = key["manual:".Length..];
            handler.UseProxy = true;
            handler.Proxy = new WebProxy(proxyUrl)
            {
                BypassProxyOnLocal = true
            };
        }
        else
        {
            handler.UseProxy = true;
            handler.Proxy = WebRequest.DefaultWebProxy;
        }

        return new HttpClient(handler, disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan // Enforced per-request by HttpResponseReader.SendWithTimeoutAsync
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var client in _clients.Values)
        {
            client.Dispose();
        }

        _clients.Clear();
    }
}
