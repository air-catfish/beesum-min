using System.Net;

namespace Beesum.Mcp;

/// <summary>Configuration for the optional MCP Streamable HTTP transport.</summary>
internal sealed record HttpMcpOptions
{
    public const string DefaultBindAddress = "127.0.0.1";
    public const int DefaultPort = 8080;

    /// <summary>Whether the HTTP transport was requested.</summary>
    public bool Enabled { get; init; }

    public int Port { get; init; } = DefaultPort;

    /// <summary>IP address to listen on. Loopback by default.</summary>
    public string BindAddress { get; init; } = DefaultBindAddress;

    /// <summary>Bearer token; when set, every request must send it.</summary>
    public string? BearerToken { get; init; }

    public bool IsLoopback =>
        IPAddress.TryParse(BindAddress, out var address) && IPAddress.IsLoopback(address);

    /// <summary>Host part of the listener prefix (IPv6 addresses need brackets).</summary>
    public string PrefixHost => BindAddress.Contains(':') ? $"[{BindAddress}]" : BindAddress;

    public string Endpoint => $"/mcp";
}

internal static class HttpMcpOptionsParser
{
    public const string Usage = """
        Usage: beesum-mcp [--version] [--help] [--doctor]
               beesum-mcp --http [options]

        Without --http the server speaks MCP over stdio.

        Diagnostics:
          --doctor               Check yt-dlp discovery, the cache directory, and
                                 the configured provider. Exits non-zero on failure.

        HTTP options:
          --http                 Enable the Streamable HTTP transport (POST /mcp).
          --port <port>          TCP port (default: 8080).
          --bind <address>       IP address to bind (default: 127.0.0.1). Binding a
                                 non-loopback address requires a bearer token.
          --http-token <token>   Bearer token clients must send. Prefer the
                                 BEESUM_HTTP_TOKEN environment variable so the token
                                 does not show up in the process list.

        The HTTP transport is stateless: no Mcp-Session-Id is issued and GET/DELETE
        return 405 because this server has no server-initiated messages.
        """;

    public static bool TryParse(
        string[] args,
        string? environmentToken,
        out HttpMcpOptions options,
        out string? error)
    {
        options = new HttpMcpOptions();
        error = null;

        var enabled = false;
        int? port = null;
        string? bind = null;
        string? token = null;

        for (var i = 0; i < args.Length; i++)
        {
            var (name, inlineValue) = Split(args[i]);
            switch (name)
            {
                case "--http":
                    enabled = true;
                    break;

                case "--port":
                    if (!TakeValue(args, ref i, inlineValue, out var portText)
                        || !int.TryParse(portText, out var parsedPort)
                        || parsedPort is < 1 or > 65535)
                    {
                        error = "--port expects a number between 1 and 65535.";
                        return false;
                    }

                    port = parsedPort;
                    break;

                case "--bind":
                    if (!TakeValue(args, ref i, inlineValue, out var bindText)
                        || string.IsNullOrWhiteSpace(bindText))
                    {
                        error = "--bind expects an IP address such as 127.0.0.1 or 0.0.0.0.";
                        return false;
                    }

                    bindText = bindText.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                        ? DefaultBindText
                        : bindText;
                    if (!IPAddress.TryParse(bindText, out _))
                    {
                        error = "--bind expects an IP address such as 127.0.0.1 or 0.0.0.0.";
                        return false;
                    }

                    bind = bindText;
                    break;

                case "--http-token":
                    if (!TakeValue(args, ref i, inlineValue, out var tokenText)
                        || string.IsNullOrWhiteSpace(tokenText))
                    {
                        error = "--http-token expects a token.";
                        return false;
                    }

                    token = tokenText;
                    break;

                default:
                    error = $"Unknown option: {args[i]}. Use --help for the list.";
                    return false;
            }
        }

        if (!enabled)
        {
            if (port is not null || bind is not null || token is not null)
            {
                error = "--port, --bind and --http-token require --http.";
                return false;
            }

            options = options with { Enabled = false };
            return true;
        }

        token ??= string.IsNullOrWhiteSpace(environmentToken) ? null : environmentToken;
        if (token is { Length: < 8 })
        {
            error = "The bearer token must be at least 8 characters long.";
            return false;
        }

        options = options with
        {
            Enabled = true,
            Port = port ?? HttpMcpOptions.DefaultPort,
            BindAddress = bind ?? HttpMcpOptions.DefaultBindAddress,
            BearerToken = token,
        };

        if (!options.IsLoopback && options.BearerToken is null)
        {
            error = $"Binding {options.BindAddress} requires a bearer token " +
                    "(set BEESUM_HTTP_TOKEN or pass --http-token).";
            return false;
        }

        return true;
    }

    private const string DefaultBindText = HttpMcpOptions.DefaultBindAddress;

    private static (string Name, string? InlineValue) Split(string arg)
    {
        var equals = arg.IndexOf('=');
        return equals < 0 ? (arg, null) : (arg[..equals], arg[(equals + 1)..]);
    }

    private static bool TakeValue(string[] args, ref int index, string? inlineValue, out string value)
    {
        if (inlineValue is not null)
        {
            value = inlineValue;
            return true;
        }

        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            value = string.Empty;
            return false;
        }

        value = args[++index];
        return true;
    }
}
