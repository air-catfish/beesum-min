using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using Beesum.Core.Abstractions;
using Beesum.Core.DependencyInjection;
using Beesum.Mcp;
using Microsoft.Extensions.DependencyInjection;

if (args.Contains("--version", StringComparer.Ordinal))
{
    Console.WriteLine($"beesum-mcp {McpServer.Version}");
    return 0;
}

if (args.Contains("--help", StringComparer.Ordinal) || args.Contains("-h", StringComparer.Ordinal))
{
    Console.WriteLine(HttpMcpOptionsParser.Usage);
    return 0;
}

if (args.Contains("--doctor", StringComparer.Ordinal))
{
    var doctorServices = new ServiceCollection();
    doctorServices.AddBeesum(McpOptions.Configure);

    await using var doctorProvider = doctorServices.BuildServiceProvider();
    return await McpDoctor.RunAsync(
        doctorProvider,
        Console.Out,
        Environment.GetEnvironmentVariable,
        CancellationToken.None);
}

var environmentToken = Environment.GetEnvironmentVariable("BEESUM_HTTP_TOKEN");
if (!HttpMcpOptionsParser.TryParse(args, environmentToken, out var httpOptions, out var argumentError))
{
    Console.Error.WriteLine($"beesum-mcp: {argumentError}");
    Console.Error.WriteLine();
    Console.Error.WriteLine(HttpMcpOptionsParser.Usage);
    return 2;
}

var services = new ServiceCollection();
services.AddBeesum(McpOptions.Configure);

await using var provider = services.BuildServiceProvider();
var server = new McpServer(
    provider.GetRequiredService<ISummarizerPipelineFactory>(),
    provider.GetRequiredService<ISubtitleParser>(),
    McpOptions.DefaultProvider,
    McpOptions.UrlPolicy,
    logger: new StderrLogger<McpServer>());

if (httpOptions.Enabled)
{
    using var http = new HttpMcpServer(server, httpOptions, new StderrLogger<HttpMcpServer>());
    try
    {
        http.Start();
    }
    catch (Exception ex) when (ex is HttpListenerException or PlatformNotSupportedException)
    {
        Console.Error.WriteLine($"beesum-mcp: cannot listen on {http.Url}: {ex.Message}");
        if (!httpOptions.IsLoopback)
            Console.Error.WriteLine("Binding a non-loopback address may require administrator rights or a URL ACL.");
        return 1;
    }

    Console.Error.WriteLine($"beesum-mcp {McpServer.Version} listening on {http.Url}");
    Console.Error.WriteLine(httpOptions.BearerToken is null
        ? "Bearer token: not configured (loopback-only by default)."
        : "Bearer token: required.");

    using var shutdown = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        shutdown.Cancel();
    };

    // docker stop sends SIGTERM; drain in-flight requests instead of dying abruptly.
    using var sigterm = CreateSigtermRegistration(shutdown);

    await http.RunAsync(shutdown.Token);
    Console.Error.WriteLine("beesum-mcp http: stopped");
    return 0;
}

Console.Error.WriteLine($"beesum-mcp {McpServer.Version} ready on stdio");

// MCP messages are UTF-8 JSON. Use explicit streams instead of Console.In/Out, whose
// encoding on Windows follows the console code page (for example 866 on a Russian system).
var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
using var stdin = new StreamReader(Console.OpenStandardInput(), utf8);
using var stdout = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };
await server.RunAsync(stdin, stdout, CancellationToken.None);
return 0;

static PosixSignalRegistration? CreateSigtermRegistration(CancellationTokenSource shutdown)
{
    if (OperatingSystem.IsWindows()) return null;

    try
    {
        return PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
        {
            context.Cancel = true;
            shutdown.Cancel();
        });
    }
    catch (PlatformNotSupportedException)
    {
        return null;
    }
}
