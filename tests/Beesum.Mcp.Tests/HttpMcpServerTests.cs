using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Beesum.Core.Abstractions;
using Beesum.Core.DependencyInjection;
using Beesum.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Beesum.Mcp.Tests;

public class HttpMcpServerTests
{
    private const string InitializeJson =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""";

    [Fact]
    public async Task Initialize_ReturnsProtocolVersionAndServerInfo()
    {
        await using var server = TestServer.Start();
        using var response = await PostAsync(server.Client, InitializeJson);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var result = document.RootElement.GetProperty("result");
        Assert.Equal("2025-06-18", result.GetProperty("protocolVersion").GetString());
        Assert.Equal("beesum-min", result.GetProperty("serverInfo").GetProperty("name").GetString());
    }

    [Fact]
    public async Task ToolsList_ReturnsGetTranscript()
    {
        await using var server = TestServer.Start();
        using var response = await PostAsync(
            server.Client,
            """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var tools = document.RootElement.GetProperty("result").GetProperty("tools");
        Assert.Contains(tools.EnumerateArray(), tool =>
            tool.GetProperty("name").GetString() == "get_transcript");
    }

    [Fact]
    public async Task Notification_Returns202WithoutBody()
    {
        await using var server = TestServer.Start();
        using var response = await PostAsync(
            server.Client,
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task MissingOrWrongBearerToken_Returns401()
    {
        await using var server = TestServer.Start("long-enough-token");

        using var missing = await PostAsync(server.Client, InitializeJson);
        Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        Assert.Equal("Bearer", missing.Headers.WwwAuthenticate.ToString());

        using var wrong = await PostAsync(server.Client, InitializeJson, token: "wrong-token");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        using var accepted = await PostAsync(server.Client, InitializeJson, token: "long-enough-token");
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task Get_Returns405WithAllowPost()
    {
        await using var server = TestServer.Start();
        using var request = new HttpRequestMessage(HttpMethod.Get, "mcp");
        using var response = await server.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Contains("POST", response.Content.Headers.Allow);
    }

    [Fact]
    public async Task ForeignOrigin_Returns403()
    {
        await using var server = TestServer.Start();
        using var response = await PostAsync(server.Client, InitializeJson, origin: "https://evil.example");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UnknownPath_Returns404()
    {
        await using var server = TestServer.Start();
        using var response = await PostAsync(server.Client, InitializeJson, path: "other");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UnsupportedProtocolVersion_Returns400()
    {
        await using var server = TestServer.Start();
        using var response = await PostAsync(server.Client, InitializeJson, protocolVersion: "1999-01-01");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task BatchRequest_Returns400()
    {
        await using var server = TestServer.Start();
        using var response = await PostAsync(
            server.Client,
            """[{"jsonrpc":"2.0","id":1,"method":"ping"}]""");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task WrongContentType_Returns415()
    {
        await using var server = TestServer.Start();
        using var request = new HttpRequestMessage(HttpMethod.Post, "mcp")
        {
            Content = new StringContent(InitializeJson, Encoding.UTF8, "text/plain"),
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");

        using var response = await server.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task LoopbackOrigin_IsAccepted()
    {
        await using var server = TestServer.Start();
        using var response = await PostAsync(server.Client, InitializeJson, origin: "http://127.0.0.1:1234");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("127.0.0.1", true, true)]
    [InlineData("localhost", true, true)]
    [InlineData("[::1]", true, true)]
    [InlineData("attacker.example", true, false)]
    [InlineData("attacker.example", false, true)]
    [InlineData("", true, false)]
    public void HostCheck_OnlyRestrictsLoopbackListeners(string host, bool loopback, bool expected) =>
        Assert.Equal(expected, HttpMcpServer.IsHostAllowed(host, loopback));

    [Fact]
    public async Task ThirtyTwoConcurrentRequests_AllComplete()
    {
        await using var server = TestServer.Start();

        var responses = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ =>
            PostAsync(server.Client, """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""")));

        try
        {
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string json,
        string? token = null,
        string path = "mcp",
        string? origin = null,
        string? protocolVersion = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");

        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (origin is not null)
            request.Headers.TryAddWithoutValidation("Origin", origin);
        if (protocolVersion is not null)
            request.Headers.TryAddWithoutValidation("MCP-Protocol-Version", protocolVersion);

        return await client.SendAsync(request);
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private sealed class TestServer : IAsyncDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly HttpMcpServer _server;
        private readonly CancellationTokenSource _cts;
        private readonly Task _run;

        private TestServer(
            ServiceProvider provider,
            HttpMcpServer server,
            HttpClient client,
            Task run,
            CancellationTokenSource cts)
        {
            _provider = provider;
            _server = server;
            Client = client;
            _run = run;
            _cts = cts;
        }

        public HttpClient Client { get; }

        public static TestServer Start(string? token = null)
        {
            var services = new ServiceCollection();
            services.AddBeesum(options => options.OllamaBaseUrl = null);

            var provider = services.BuildServiceProvider();
            var mcp = new McpServer(
                provider.GetRequiredService<ISummarizerPipelineFactory>(),
                provider.GetRequiredService<ISubtitleParser>(),
                "transcript-only");

            var port = FreePort();
            var server = new HttpMcpServer(mcp, new HttpMcpOptions
            {
                Enabled = true,
                Port = port,
                BindAddress = "127.0.0.1",
                BearerToken = token,
            });

            server.Start();
            var cts = new CancellationTokenSource();
            var run = server.RunAsync(cts.Token);
            var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };

            return new TestServer(provider, server, client, run, cts);
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            try
            {
                await _run.WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (Exception)
            {
                // Shutdown is best-effort in tests.
            }

            Client.Dispose();
            _server.Dispose();
            await _provider.DisposeAsync();
            _cts.Dispose();
        }
    }
}
