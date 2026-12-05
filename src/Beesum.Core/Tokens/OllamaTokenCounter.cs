using System.Net.Http.Json;
using System.Text.Json;
using Beesum.Core.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Beesum.Core.Tokens;

/// <summary>
/// Counts tokens with Ollama's <c>/api/tokenize</c> endpoint when it is reachable, and
/// falls back to the heuristic otherwise. The reachability probe runs once and the
/// answer is remembered for the lifetime of the counter.
/// </summary>
internal sealed class OllamaTokenCounter : ITokenCounter
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string _baseUrl;
    private readonly string _model;
    private readonly ILogger<OllamaTokenCounter> _logger;
    private readonly HeuristicTokenCounter _fallback = new();
    private readonly object _gate = new();
    private HttpClient? _client;
    private bool? _available;

    /// <summary>Creates a counter that talks to an Ollama server.</summary>
    /// <param name="httpClientFactory">Factory that yields the client for tokenize calls.</param>
    /// <param name="baseUrl">Ollama base URL, e.g. <c>http://localhost:11434</c>.</param>
    /// <param name="model">Model name sent to <c>/api/tokenize</c>.</param>
    /// <param name="logger">Optional logger; <c>null</c> uses a no-op logger.</param>
    public OllamaTokenCounter(
        IHttpClientFactory httpClientFactory,
        string baseUrl,
        string model,
        ILogger<OllamaTokenCounter>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        _httpClientFactory = httpClientFactory;
        _baseUrl = baseUrl.TrimEnd('/');
        _model = model;
        _logger = logger ?? NullLogger<OllamaTokenCounter>.Instance;
    }

    /// <inheritdoc />
    public string Id => "ollama";

    /// <summary>
    /// Probes <c>/api/tokenize</c> once and remembers whether it answered. The result is
    /// also what <see cref="Count"/> uses to decide between the tokenizer and the fallback.
    /// </summary>
    public bool IsReachable()
    {
        lock (_gate)
        {
            if (_available.HasValue) return _available.Value;

            _available = Probe();
            return _available.Value;
        }
    }

    /// <inheritdoc />
    public int Count(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        if (!IsReachable()) return _fallback.Count(text);

        try
        {
            _client ??= _httpClientFactory.CreateClient("ollama");

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_baseUrl}/api/tokenize")
            {
                Content = JsonContent.Create(new { model = _model, prompt = text }),
            };
            using var response = _client.Send(request);

            if (!response.IsSuccessStatusCode)
                return _fallback.Count(text);

            using var doc = JsonDocument.Parse(ReadBody(response));
            return doc.RootElement.TryGetProperty("tokens", out var tokens) &&
                   tokens.ValueKind == JsonValueKind.Array
                ? tokens.GetArrayLength()
                : _fallback.Count(text);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            _logger.LogDebug(ex, "Ollama tokenize failed; falling back to the heuristic.");
            return _fallback.Count(text);
        }
    }

    private bool Probe()
    {
        try
        {
            _client ??= _httpClientFactory.CreateClient("ollama");

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{_baseUrl}/api/tokenize")
            {
                Content = JsonContent.Create(new { model = _model, prompt = "probe" }),
            };
            using var response = _client.Send(request);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogDebug("Ollama tokenize probe failed with HTTP {StatusCode}.", (int)response.StatusCode);
                return false;
            }

            using var doc = JsonDocument.Parse(ReadBody(response));
            var ok = doc.RootElement.TryGetProperty("tokens", out var tokens) &&
                     tokens.ValueKind == JsonValueKind.Array;
            _logger.LogDebug("Ollama tokenize probe for {Model}: {Status}.", _model, ok ? "available" : "unexpected response");
            return ok;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            _logger.LogDebug(ex, "Ollama tokenize probe failed.");
            return false;
        }
    }

    private static string ReadBody(HttpResponseMessage response) =>
        response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
}
