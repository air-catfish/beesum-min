using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Beesum.Mcp;

/// <summary>
/// Minimal MCP Streamable HTTP host (protocol 2025-03-26 / 2025-06-18) on
/// <see cref="HttpListener"/>. The transport is stateless: a POST to <c>/mcp</c>
/// carries one JSON-RPC message and gets a JSON response. GET and DELETE return
/// 405 because this server has no server-initiated messages and no sessions.
/// </summary>
internal sealed class HttpMcpServer : IDisposable
{
    private const int MaxBodyBytes = 1_048_576;
    private const int MaxConcurrentRequests = 16;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(10);
    private static readonly string[] SupportedProtocolVersions =
        { "2024-11-05", "2025-03-26", "2025-06-18" };

    private readonly McpServer _server;
    private readonly HttpMcpOptions _options;
    private readonly ILogger<HttpMcpServer> _logger;
    private readonly HttpListener _listener = new();
    private readonly SemaphoreSlim _limit = new(MaxConcurrentRequests);
    private readonly object _pendingLock = new();
    private readonly List<Task> _pending = new();
    private int _started;

    public HttpMcpServer(McpServer server, HttpMcpOptions options, ILogger<HttpMcpServer>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(options);

        _server = server;
        _options = options;
        _logger = logger ?? NullLogger<HttpMcpServer>.Instance;

        // HttpListener accepts "*" (not a literal 0.0.0.0) for any-address prefixes.
        var prefixHost = options.BindAddress is "0.0.0.0" or "::" ? "*" : options.PrefixHost;
        _listener.Prefixes.Add($"http://{prefixHost}:{options.Port}/");
    }

    /// <summary>Full endpoint URL, for logs and documentation.</summary>
    public string Url => $"http://{_options.PrefixHost}:{_options.Port}{_options.Endpoint}";

    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1) return;
        _listener.Start();
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        Start();

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync()
                        .WaitAsync(cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) { break; }
                catch (HttpListenerException) { break; }
                catch (ObjectDisposedException) { break; }

                Track(HandleContextAsync(context, cancellationToken));
            }
        }
        finally
        {
            await DrainAsync().ConfigureAwait(false);
        }
    }

    private async Task HandleContextAsync(HttpListenerContext context, CancellationToken cancellationToken)
    {
        try
        {
            await _limit.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            context.Response.Abort();
            return;
        }

        try
        {
            await HandleAsync(context, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            context.Response.Abort();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error while handling an MCP HTTP request.");
            try
            {
                await WriteJsonAsync(context.Response, 500, ErrorBody(-32603, "Internal error"))
                    .ConfigureAwait(false);
            }
            catch (Exception)
            {
                context.Response.Abort();
            }
        }
        finally
        {
            try { context.Response.Close(); } catch (Exception) { /* client is gone */ }
            _limit.Release();
        }
    }

    private async Task HandleAsync(HttpListenerContext context, CancellationToken cancellationToken)
    {
        var request = context.Request;
        var response = context.Response;
        response.AddHeader("Cache-Control", "no-store");
        response.AddHeader("X-Content-Type-Options", "nosniff");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);

        if (!string.Equals(request.Url?.AbsolutePath, _options.Endpoint, StringComparison.Ordinal))
        {
            await WriteJsonAsync(response, 404, ErrorBody(-32600, "Not found"), timeout.Token).ConfigureAwait(false);
            return;
        }

        if (!IsOriginAllowed(request))
        {
            await WriteJsonAsync(response, 403, ErrorBody(-32600, "Forbidden origin"), timeout.Token).ConfigureAwait(false);
            return;
        }

        if (!IsHostAllowed(request))
        {
            await WriteJsonAsync(response, 403, ErrorBody(-32600, "Forbidden host"), timeout.Token).ConfigureAwait(false);
            return;
        }

        if (!IsAuthorized(request))
        {
            response.AddHeader("WWW-Authenticate", "Bearer");
            await WriteJsonAsync(response, 401, ErrorBody(-32600, "Unauthorized"), timeout.Token).ConfigureAwait(false);
            return;
        }

        if (!string.Equals(request.HttpMethod, "POST", StringComparison.Ordinal))
        {
            response.AddHeader("Allow", "POST");
            await WriteJsonAsync(response, 405, ErrorBody(-32600, "Method not allowed"), timeout.Token).ConfigureAwait(false);
            return;
        }

        if (!IsJsonContentType(request.ContentType))
        {
            await WriteJsonAsync(response, 415, ErrorBody(-32600, "Content-Type must be application/json"), timeout.Token)
                .ConfigureAwait(false);
            return;
        }

        if (!AcceptAllowsJson(request))
        {
            await WriteJsonAsync(response, 406, ErrorBody(-32600, "Accept must allow application/json"), timeout.Token)
                .ConfigureAwait(false);
            return;
        }

        var protocolVersion = request.Headers["MCP-Protocol-Version"];
        if (protocolVersion is not null &&
            !SupportedProtocolVersions.Contains(protocolVersion, StringComparer.Ordinal))
        {
            await WriteJsonAsync(response, 400, ErrorBody(-32600, $"Unsupported MCP-Protocol-Version: {protocolVersion}"), timeout.Token)
                .ConfigureAwait(false);
            return;
        }

        var body = await ReadBodyAsync(request.InputStream, timeout.Token).ConfigureAwait(false);
        if (body is null)
        {
            await WriteJsonAsync(response, 413, ErrorBody(-32600, "Request body is too large"), timeout.Token)
                .ConfigureAwait(false);
            return;
        }

        // MCP does not use JSON-RPC batches (removed in 2025-06-18).
        if (body.TrimStart('\uFEFF', ' ', '\t', '\r', '\n').StartsWith('['))
        {
            await WriteJsonAsync(response, 400, ErrorBody(-32600, "Batch requests are not supported"), timeout.Token)
                .ConfigureAwait(false);
            return;
        }

        var message = await _server.HandleMessageAsync(body, timeout.Token).ConfigureAwait(false);
        if (message.ResponseJson is null)
        {
            response.StatusCode = 202;
            response.ContentLength64 = 0;
            return;
        }

        await WriteJsonAsync(response, 200, message.ResponseJson, timeout.Token).ConfigureAwait(false);
    }

    private bool IsOriginAllowed(HttpListenerRequest request)
    {
        var origin = request.Headers["Origin"];
        if (string.IsNullOrEmpty(origin)) return true;

        return Uri.TryCreate(origin, UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
               && uri.IsLoopback;
    }

    private bool IsHostAllowed(HttpListenerRequest request) =>
        IsHostAllowed(request.Url?.Host, _options.IsLoopback);

    internal static bool IsHostAllowed(string? host, bool isLoopback)
    {
        if (!isLoopback) return true;

        if (string.IsNullOrEmpty(host)) return false;

        host = host.Trim('[', ']');
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
               || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));
    }

    private bool IsAuthorized(HttpListenerRequest request)
    {
        if (_options.BearerToken is null) return true;

        var header = request.Headers["Authorization"];
        const string scheme = "Bearer ";
        if (string.IsNullOrEmpty(header) ||
            !header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var provided = header[scheme.Length..].Trim();
        var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        var expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(_options.BearerToken));
        return CryptographicOperations.FixedTimeEquals(providedHash, expectedHash);
    }

    private static bool IsJsonContentType(string? contentType) =>
        contentType is not null &&
        contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase);

    private static bool AcceptAllowsJson(HttpListenerRequest request)
    {
        var accepts = request.AcceptTypes;
        if (accepts is null || accepts.Length == 0) return true;

        foreach (var accept in accepts)
        {
            if (accept.Contains("application/json", StringComparison.OrdinalIgnoreCase) ||
                accept.Contains("text/event-stream", StringComparison.OrdinalIgnoreCase) ||
                accept.Contains("*/*", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Returns the request body, or <c>null</c> when it exceeds the limit.</summary>
    private static async Task<string?> ReadBodyAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            if (buffer.Length + read > MaxBodyBytes) return null;
            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static async Task WriteJsonAsync(
        HttpListenerResponse response,
        int status,
        string json,
        CancellationToken cancellationToken = default)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        response.StatusCode = status;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }

    private static string ErrorBody(int code, string message) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["jsonrpc"] = "2.0",
            ["id"] = null,
            ["error"] = new Dictionary<string, object?>
            {
                ["code"] = code,
                ["message"] = message,
            },
        });

    private void Track(Task task)
    {
        lock (_pendingLock)
        {
            _pending.RemoveAll(static t => t.IsCompleted);
            _pending.Add(task);
        }
    }

    private async Task DrainAsync()
    {
        Task[] tasks;
        lock (_pendingLock)
        {
            tasks = _pending.ToArray();
        }

        try
        {
            await Task.WhenAll(tasks).WaitAsync(DrainTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _logger.LogWarning(
                "MCP HTTP shutdown timed out with {Pending} request(s) still running.",
                tasks.Count(task => !task.IsCompleted));
        }
    }

    public void Dispose()
    {
        try
        {
            if (_listener.IsListening) _listener.Stop();
        }
        catch (ObjectDisposedException) { /* Start() failed and closed the listener */ }
        catch (HttpListenerException) { /* already stopped */ }
        finally
        {
            try { _listener.Close(); } catch (ObjectDisposedException) { }
            _limit.Dispose();
        }
    }
}
