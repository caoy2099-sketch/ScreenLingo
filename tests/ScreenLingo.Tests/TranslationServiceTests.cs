using System.Net;
using System.Text;
using ScreenLingo.Core.Models;
using ScreenLingo.Core.Translation;
using Xunit;

namespace ScreenLingo.Tests;

public sealed class TranslationServiceTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;
        public List<Uri> SeenUris { get; } = [];
        public List<string> SeenBodies { get; } = [];

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri is not null)
            {
                SeenUris.Add(request.RequestUri);
            }

            if (request.Content is not null)
            {
                SeenBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }
            else
            {
                SeenBodies.Add(string.Empty);
            }

            return await _handler(request, cancellationToken);
        }
    }

    [Theory]
    [InlineData("Hello world", "zh-Hans", true)]
    [InlineData("TypeError: undefined", "zh-Hans", true)]
    [InlineData("12:45", "zh-Hans", false)]
    [InlineData("100%", "zh-Hans", false)]
    [InlineData("简体中文界面", "zh-Hans", false)]
    [InlineData("こんにちは世界", "zh-Hans", true)]
    [InlineData("中文翻译成英文", "en", true)]
    [InlineData("Already English", "en", false)]
    public void TranslationTextFilter_SkipsNoiseAndAlreadyTargetLanguage(string text, string target, bool expected)
    {
        Assert.Equal(expected, TranslationTextFilter.ShouldTranslate(text, target));
    }

    [Fact]
    public void TextChunker_PreservesSurrogatePairsAndAllContent()
    {
        string input = "Line one 🚀🔥 end.\nLine two with more text.";
        var chunks = TextChunker.Split(input, 12);

        Assert.Equal(input, string.Concat(chunks));
        foreach (string chunk in chunks)
        {
            Assert.False(char.IsHighSurrogate(chunk[^1]));
            Assert.False(char.IsLowSurrogate(chunk[0]));
        }
    }

    [Fact]
    public void OpenAIEndpoint_RejectsRemoteHttpAndCredentials_AllowsLoopbackHttpAndRemoteHttps()
    {
        Assert.Equal(
            "http://127.0.0.1:11434/v1/chat/completions",
            OpenAICompatibleProvider.NormalizeChatCompletionsEndpoint("http://127.0.0.1:11434/v1").ToString());

        Assert.Equal(
            "https://api.example.com/v1/chat/completions",
            OpenAICompatibleProvider.NormalizeChatCompletionsEndpoint("https://api.example.com/v1").ToString());

        Assert.Throws<TranslationException>(() =>
            OpenAICompatibleProvider.NormalizeChatCompletionsEndpoint("http://api.example.com/v1"));

        Assert.Throws<TranslationException>(() =>
            OpenAICompatibleProvider.NormalizeChatCompletionsEndpoint("https://user:pass@api.example.com/v1"));
    }

    [Fact]
    public async Task GoogleProvider_TranslatesAndBlocksRedirects()
    {
        using var handler = new StubHttpMessageHandler((req, _) =>
        {
            if (req.RequestUri!.AbsoluteUri.Contains("tl=zh-CN"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(")]}'\n[[[\"你好，世界\",\"Hello, world\",null,null,10]]]", Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect));
        });

        using var client = new HttpClient(handler);
        var provider = new GoogleTranslationProvider(_ => client);

        string translated = await provider.TranslateAsync(new TranslationRequest(
            "Hello, world",
            "auto",
            "zh-Hans",
            AppSettings.Default with { Provider = TranslationProviderKind.Google }));

        Assert.Equal("你好，世界", translated);

        // Redirect must be blocked rather than silently followed.
        var ex = await Assert.ThrowsAsync<TranslationException>(() => provider.TranslateAsync(new TranslationRequest(
            "Hello",
            "auto",
            "en",
            AppSettings.Default with { Provider = TranslationProviderKind.Google })));
        Assert.Equal("REDIRECT_BLOCKED", ex.Code);
    }

    [Fact]
    public async Task BingProvider_FallsBackFromCnToGlobalFixedOriginAndTranslates()
    {
        using var handler = new StubHttpMessageHandler((req, _) =>
        {
            if (req.RequestUri!.Host == "cn.bing.com")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found));
            }

            if (req.Method == HttpMethod.Get && req.RequestUri.AbsolutePath == "/translator")
            {
                var resp = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "<script>var params_AbusePreventionHelper = [123456,\"tok-xyz\",3600000]; IG:\"ABCDEF123\";</script><div id=\"tta_outGDCont\" data-iid=\"translator.5030\"></div>",
                        Encoding.UTF8,
                        "text/html")
                };
                resp.Headers.Add("Set-Cookie", "MUID=abc123; path=/");
                return Task.FromResult(resp);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[{\"translations\":[{\"text\":\"连接成功\",\"to\":\"zh-Hans\"}]}]", Encoding.UTF8, "application/json")
            });
        });

        using var client = new HttpClient(handler);
        var provider = new BingTranslationProvider(_ => client);

        string translated = await provider.TranslateAsync(new TranslationRequest(
            "Connected successfully",
            "auto",
            "zh-Hans",
            AppSettings.Default with { Provider = TranslationProviderKind.Bing }));

        Assert.Equal("连接成功", translated);
        Assert.Equal(3, handler.SeenUris.Count);
        Assert.Equal("cn.bing.com", handler.SeenUris[0].Host);
        Assert.Equal("www.bing.com", handler.SeenUris[1].Host);
        Assert.Equal("www.bing.com", handler.SeenUris[2].Host);
    }

    [Fact]
    public async Task BatchCoordinator_UsesSingleNewlineCallForGoogleAndFallsBackOnLineMismatch()
    {
        int callCount = 0;
        using var handler = new StubHttpMessageHandler((req, _) =>
        {
            callCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[[[\"文件\\n编辑\\n视图\",\"File\\nEdit\\nView\"]]]", Encoding.UTF8, "application/json")
            });
        });

        using var client = new HttpClient(handler);
        var router = new TranslationRouter(
            new BingTranslationProvider(_ => client),
            new GoogleTranslationProvider(_ => client),
            new OpenAICompatibleProvider((_, _) => client));
        var coordinator = new BatchTranslationCoordinator(router);

        var items = new List<BatchTranslationItem>
        {
            new(0, "File"),
            new(1, "Edit"),
            new(2, "View")
        };

        var result = await coordinator.TranslateBlocksAsync(
            items,
            AppSettings.Default with { Provider = TranslationProviderKind.Google },
            string.Empty,
            "zh-Hans");

        Assert.Equal(1, callCount);
        Assert.Equal("文件", result.Translations[0]);
        Assert.Equal("编辑", result.Translations[1]);
        Assert.Equal("视图", result.Translations[2]);
    }

    [Fact]
    public async Task BatchCoordinator_UsesStructuredJsonForOpenAIAndStripsCodeFences()
    {
        int calls = 0;
        using var handler = new StubHttpMessageHandler((_, _) =>
        {
            calls++;
            string body = "{\"choices\":[{\"message\":{\"content\":\"```json\\n{\\\"0\\\":\\\"设置\\\",\\\"1\\\":\\\"退出\\\"}\\n```\"}}]}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        });

        using var client = new HttpClient(handler);
        var router = new TranslationRouter(
            new BingTranslationProvider(_ => client),
            new GoogleTranslationProvider(_ => client),
            new OpenAICompatibleProvider((_, _) => client));
        var coordinator = new BatchTranslationCoordinator(router);

        var items = new List<BatchTranslationItem>
        {
            new(0, "Settings"),
            new(1, "Exit")
        };

        var result = await coordinator.TranslateBlocksAsync(
            items,
            AppSettings.Default with
            {
                Provider = TranslationProviderKind.OpenAI,
                OpenAIEndpoint = "http://127.0.0.1:11434/v1",
                OpenAIModel = "qwen3:1.7b"
            },
            "sk-test",
            "zh-Hans");

        Assert.Equal(1, calls);
        Assert.Equal("设置", result.Translations[0]);
        Assert.Equal("退出", result.Translations[1]);
    }

    [Fact]
    public async Task BatchCoordinator_FallsBackToIndividualCallsWhenNewlineCountMismatches()
    {
        int calls = 0;
        using var handler = new StubHttpMessageHandler((req, _) =>
        {
            calls++;
            // First batched call deliberately drops a line; subsequent individual calls succeed.
            string json = calls == 1
                ? "[[[\"只有一行\",\"Line1\\nLine2\"]]]"
                : $"[[[\"译文{calls}\",\"src\"]]]";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        });

        using var client = new HttpClient(handler);
        var router = new TranslationRouter(
            new BingTranslationProvider(_ => client),
            new GoogleTranslationProvider(_ => client),
            new OpenAICompatibleProvider((_, _) => client));
        var coordinator = new BatchTranslationCoordinator(router);

        var items = new List<BatchTranslationItem>
        {
            new(0, "Line1"),
            new(1, "Line2")
        };

        var result = await coordinator.TranslateBlocksAsync(
            items,
            AppSettings.Default with { Provider = TranslationProviderKind.Google },
            string.Empty,
            "zh-Hans");

        Assert.Equal(3, calls); // 1 failed batch + 2 individual fallback requests
        Assert.Equal(2, result.Translations.Count);
        Assert.All(result.Translations.Values, v => Assert.StartsWith("译文", v));
    }

    [Fact]
    public async Task BatchCoordinator_FallsBackWhenOpenAIReturnsInvalidBatchJson()
    {
        int calls = 0;
        using var handler = new StubHttpMessageHandler((_, _) =>
        {
            calls++;
            string content = calls == 1 ? "not valid json at all" : $"单独译文{calls}";
            string body = $"{{\"choices\":[{{\"message\":{{\"content\":\"{content}\"}}}}]}}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        });

        using var client = new HttpClient(handler);
        var router = new TranslationRouter(
            new BingTranslationProvider(_ => client),
            new GoogleTranslationProvider(_ => client),
            new OpenAICompatibleProvider((_, _) => client));
        var coordinator = new BatchTranslationCoordinator(router);

        var result = await coordinator.TranslateBlocksAsync(
            [new(0, "Alpha"), new(1, "Beta")],
            AppSettings.Default with { Provider = TranslationProviderKind.OpenAI },
            string.Empty,
            "zh-Hans");

        Assert.Equal(3, calls);
        Assert.Equal(2, result.Translations.Count);
    }

    [Fact]
    public async Task HttpResponseReader_RejectsOversizedResponses()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(new byte[1024])
        };

        var ex = await Assert.ThrowsAsync<TranslationException>(() =>
            HttpResponseReader.ReadBoundedStringAsync(response, CancellationToken.None, maxBytes: 256));

        Assert.Equal("RESPONSE_TOO_LARGE", ex.Code);
    }
}
