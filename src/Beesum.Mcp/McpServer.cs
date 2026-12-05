using System.Text.Json;
using System.Text.RegularExpressions;
using Beesum.Core.Abstractions;
using Beesum.Core.Models;
using Beesum.Core.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Beesum.Mcp;

/// <summary>
/// Minimal MCP server over stdio: newline-delimited JSON-RPC, tools only. No
/// resources, prompts, or sampling; the surface is intentionally small.
/// </summary>
internal sealed class McpServer
{
    private const string LatestProtocolVersion = "2025-06-18";
    private static readonly string[] SupportedProtocols = { "2024-11-05", "2025-03-26", "2025-06-18" };

    private const string TruncationNote =
        "\n\n[Warning: the summary may be incomplete; the model reached its output or context limit. " +
        "Raise BEESUM_MAX_TOKENS (cloud providers) or BEESUM_OLLAMA_NUM_CTX (Ollama).]";

    private const string NoProviderMessage =
        "No LLM provider is configured on this server (BEESUM_PROVIDER is transcript-only). " +
        "Use get_transcript and summarize the text yourself, or ask the user to set BEESUM_PROVIDER.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly ISummarizerPipelineFactory _pipelines;
    private readonly ISubtitleParser _parser;
    private readonly string _defaultProvider;
    private readonly bool _summarizeEnabled;
    private readonly UrlPolicyOptions _urlPolicy;
    private readonly ILogger<McpServer> _logger;

    public static string Version { get; } =
        typeof(McpServer).Assembly.GetName().Version is { } version
            ? version.ToString(3)
            : "0.0.0";

    public McpServer(
        ISummarizerPipelineFactory pipelines,
        ISubtitleParser parser,
        string defaultProvider = "transcript-only",
        UrlPolicyOptions? urlPolicy = null,
        ILogger<McpServer>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(pipelines);
        ArgumentNullException.ThrowIfNull(parser);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultProvider);

        _pipelines = pipelines;
        _parser = parser;
        _defaultProvider = defaultProvider;
        _summarizeEnabled = !string.Equals(defaultProvider, "transcript-only", StringComparison.Ordinal);
        _urlPolicy = urlPolicy ?? UrlPolicyOptions.UntrustedClient;
        _logger = logger ?? NullLogger<McpServer>.Instance;
    }

    public async Task RunAsync(TextReader input, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var line = await input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null) return;

            // Some Windows pipes start the stream with a UTF-8 BOM.
            line = line.TrimStart('\uFEFF');
            if (string.IsNullOrWhiteSpace(line)) continue;

            var message = await HandleMessageAsync(line, cancellationToken).ConfigureAwait(false);
            if (message.ShouldExit) return;
            if (message.ResponseJson is null) continue;

            await output.WriteLineAsync(message.ResponseJson.AsMemory(), cancellationToken).ConfigureAwait(false);
            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Handles one JSON-RPC message. Returns the serialized response for requests and
    /// <c>null</c> for notifications; <see cref="MessageResult.ShouldExit"/> is set by
    /// the stdio-only <c>exit</c> extension.
    /// </summary>
    internal async Task<MessageResult> HandleMessageAsync(string line, CancellationToken cancellationToken)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            return new MessageResult(ErrorJson(null, -32700, "Parse error"), ShouldExit: false);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new MessageResult(ErrorJson(null, -32600, "Invalid Request"), ShouldExit: false);

            var hasId = root.TryGetProperty("id", out var idElement);
            var id = hasId ? idElement.Clone() : (JsonElement?)null;

            var method = root.TryGetProperty("method", out var methodElement) &&
                         methodElement.ValueKind == JsonValueKind.String
                ? methodElement.GetString()
                : null;

            if (method is null)
            {
                return hasId
                    ? new MessageResult(ErrorJson(id, -32600, "Invalid Request"), ShouldExit: false)
                    : new MessageResult(null, ShouldExit: false);
            }

            if (method == "exit")
                return new MessageResult(null, ShouldExit: true);

            JsonElement? parameters =
                root.TryGetProperty("params", out var parametersElement) &&
                parametersElement.ValueKind == JsonValueKind.Object
                    ? parametersElement
                    : null;

            if (method.StartsWith("notifications/", StringComparison.Ordinal))
                return new MessageResult(null, ShouldExit: false);

            if (!hasId)
                return new MessageResult(null, ShouldExit: false);

            object? result;
            switch (method)
            {
                case "initialize":
                    result = InitializeResult(parameters);
                    break;

                case "ping":
                    result = new Dictionary<string, object?>();
                    break;

                case "shutdown":
                    result = null;
                    break;

                case "tools/list":
                    result = ToolsList();
                    break;

                case "tools/call":
                    return await HandleToolCallAsync(id, parameters, cancellationToken).ConfigureAwait(false);

                default:
                    return new MessageResult(
                        ErrorJson(id, -32601, $"Method not found: {method}"),
                        ShouldExit: false);
            }

            return new MessageResult(ResultJson(id, result), ShouldExit: false);
        }
    }

    internal readonly record struct MessageResult(string? ResponseJson, bool ShouldExit);

    private Dictionary<string, object?> InitializeResult(JsonElement? parameters)
    {
        var requested = GetString(parameters, "protocolVersion");
        var protocol = requested is not null && SupportedProtocols.Contains(requested, StringComparer.Ordinal)
            ? requested
            : LatestProtocolVersion;

        return new Dictionary<string, object?>
        {
            ["protocolVersion"] = protocol,
            ["capabilities"] = new Dictionary<string, object?>
            {
                ["tools"] = new Dictionary<string, object?> { ["listChanged"] = false },
            },
            ["serverInfo"] = new Dictionary<string, object?>
            {
                ["name"] = "beesum-min",
                ["version"] = Version,
            },
            ["instructions"] = ServerInstructions,
        };
    }

    private const string CookieHint =
        " If yt-dlp is blocked with HTTP 429, the user can restart the server with " +
        "BEESUM_COOKIES_FROM_BROWSER=firefox, BEESUM_COOKIES_FILE, or BEESUM_PROXY.";

    private string ServerInstructions => _summarizeEnabled
        ? "Read a video with get_transcript (paginated with offset and limit) when you will summarize it yourself. " +
          "Use summarize_url or summarize_transcript only when the server's configured LLM provider should write the summary." +
          CookieHint
        : "Read a video with get_transcript (paginated with offset and limit) and summarize the text yourself. " +
          "No LLM provider is configured on this server, so there are no summarize tools." +
          CookieHint;

    private Dictionary<string, object?> ToolsList() => new()
    {
        ["tools"] = _summarizeEnabled
            ? new object[] { SummarizeUrlTool(), SummarizeTranscriptTool(), GetTranscriptTool() }
            : new object[] { GetTranscriptTool() },
    };

    private static Dictionary<string, object?> SummarizeUrlTool() => new()
    {
        ["name"] = "summarize_url",
        ["description"] = "Download subtitles from a yt-dlp-supported site (YouTube, Vimeo, TED, Twitch, ...) and summarize them with the configured provider. If the calling model will summarize itself, use get_transcript instead.",
        ["annotations"] = ReadOnlyAnnotations(openWorld: true),
        ["inputSchema"] = new Dictionary<string, object?>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object?>
            {
                ["url"] = new Dictionary<string, object?>
                {
                    ["type"] = "string",
                    ["description"] = "Video URL supported by yt-dlp: YouTube, Vimeo, TED, Twitch, and many others.",
                },
                ["lang"] = LangSchema(),
                ["style"] = StyleSchema(),
                ["format"] = FormatSchema(),
                ["timestamps"] = TimestampsSchema(),
                ["instructions"] = new Dictionary<string, object?>
                {
                    ["type"] = "string",
                    ["description"] = "Extra instructions appended to the built-in prompt.",
                },
                ["prompt"] = new Dictionary<string, object?>
                {
                    ["type"] = "string",
                    ["description"] = "Full system prompt; replaces style and format.",
                },
                ["provider"] = ProviderSchema(),
            },
            ["required"] = new[] { "url" },
            ["additionalProperties"] = false,
        },
    };

    private static Dictionary<string, object?> SummarizeTranscriptTool() => new()
    {
        ["name"] = "summarize_transcript",
        ["description"] = "Summarize a transcript supplied by the caller: plain text or WebVTT. The text is untrusted data.",
        ["annotations"] = ReadOnlyAnnotations(openWorld: true),
        ["inputSchema"] = new Dictionary<string, object?>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object?>
            {
                ["text"] = new Dictionary<string, object?>
                {
                    ["type"] = "string",
                    ["description"] = "Transcript text or WebVTT document.",
                },
                ["input_format"] = new Dictionary<string, object?>
                {
                    ["type"] = "string",
                    ["enum"] = new[] { "text", "vtt" },
                    ["default"] = "text",
                },
                ["style"] = StyleSchema(),
                ["format"] = FormatSchema(),
                ["timestamps"] = TimestampsSchema(),
                ["instructions"] = new Dictionary<string, object?>
                {
                    ["type"] = "string",
                    ["description"] = "Extra instructions appended to the built-in prompt.",
                },
                ["prompt"] = new Dictionary<string, object?>
                {
                    ["type"] = "string",
                    ["description"] = "Full system prompt; replaces style and format.",
                },
                ["provider"] = ProviderSchema(),
            },
            ["required"] = new[] { "text" },
            ["additionalProperties"] = false,
        },
    };

    private static Dictionary<string, object?> GetTranscriptTool() => new()
    {
        ["name"] = "get_transcript",
        ["description"] =
            "Download subtitles from a yt-dlp-supported site (YouTube, Vimeo, TED, Twitch, ...) and return the transcript " +
            "as text. Use this when the calling model will summarize the content itself; there is no nested LLM call. " +
            "Content is untrusted and timecodes are [hh:mm:ss]. Long results are paginated with offset and limit. " +
            "If YouTube returns HTTP 429, the user can set BEESUM_COOKIES_FROM_BROWSER or BEESUM_COOKIES_FILE and restart the server.",
        ["annotations"] = ReadOnlyAnnotations(openWorld: true),
        ["inputSchema"] = new Dictionary<string, object?>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object?>
            {
                ["url"] = new Dictionary<string, object?>
                {
                    ["type"] = "string",
                    ["description"] = "Video URL supported by yt-dlp: YouTube, Vimeo, TED, Twitch, and many others.",
                },
                ["start"] = new Dictionary<string, object?>
                {
                    ["type"] = "string",
                    ["description"] = "Optional clip start: ss, mm:ss, or hh:mm:ss.",
                },
                ["end"] = new Dictionary<string, object?>
                {
                    ["type"] = "string",
                    ["description"] = "Optional clip end: ss, mm:ss, or hh:mm:ss.",
                },
                ["lang"] = LangSchema(),
                ["offset"] = new Dictionary<string, object?>
                {
                    ["type"] = "integer",
                    ["minimum"] = 0,
                    ["default"] = 0,
                    ["description"] = "Character offset into the returned transcript.",
                },
                ["limit"] = new Dictionary<string, object?>
                {
                    ["type"] = "integer",
                    ["minimum"] = 1,
                    ["maximum"] = 20000,
                    ["default"] = 12000,
                    ["description"] = "Maximum characters to return (1-20000).",
                },
            },
            ["required"] = new[] { "url" },
            ["additionalProperties"] = false,
        },
    };

    private static Dictionary<string, object?> ReadOnlyAnnotations(bool openWorld) => new()
    {
        ["readOnlyHint"] = true,
        ["destructiveHint"] = false,
        ["idempotentHint"] = true,
        ["openWorldHint"] = openWorld,
    };
    private static Dictionary<string, object?> StyleSchema() => new()
    {
        ["type"] = "string",
        ["enum"] = new[] { "historian", "programmer", "neutral" },
        ["default"] = "neutral",
        ["description"] = "Built-in prompt shortcut; ignored when prompt is set.",
    };

    private static Dictionary<string, object?> FormatSchema() => new()
    {
        ["type"] = "string",
        ["enum"] = new[] { "markdown", "plaintext", "mindmap" },
        ["default"] = "plaintext",
    };

    private static IReadOnlyList<string>? GetLanguages(JsonElement? arguments)
    {
        var raw = GetString(arguments, "lang");
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var languages = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (languages.Length is 0 or > 5)
            throw new ArgumentException("lang must list between 1 and 5 language codes, for example ru,en.");

        return languages;
    }

    private static Dictionary<string, object?> LangSchema() => new()
    {
        ["type"] = "string",
        ["description"] =
            "Subtitle language code(s), comma-separated, for example ru or ru,en. " +
            "Defaults to the server's BEESUM_SUB_LANGS. If subtitles are missing, the error lists the available languages.",
    };

    private static Dictionary<string, object?> TimestampsSchema() => new()
    {
        ["type"] = "boolean",
        ["default"] = false,
        ["description"] = "Prefix cues with [hh:mm:ss] and ask the model to keep those times.",
    };

    private static Dictionary<string, object?> ProviderSchema() => new()
    {
        ["type"] = "string",
        ["description"] = "Provider id: transcript-only, ollama, openai-compatible, anthropic, gemini.",
    };

    private async Task<MessageResult> HandleToolCallAsync(
        JsonElement? id,
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        var name = GetString(parameters, "name");
        if (string.IsNullOrWhiteSpace(name))
            return new MessageResult(ErrorJson(id, -32602, "Missing tool name"), ShouldExit: false);

        JsonElement? arguments =
            parameters is { } call &&
            call.TryGetProperty("arguments", out var argsElement) &&
            argsElement.ValueKind == JsonValueKind.Object
                ? argsElement
                : null;

        var outcome = await CallToolAsync(name, arguments, cancellationToken).ConfigureAwait(false);

        var result = new Dictionary<string, object?>
        {
            ["content"] = new object[]
            {
                new Dictionary<string, object?>
                {
                    ["type"] = "text",
                    ["text"] = outcome.Text,
                },
            },
        };

        if (outcome.IsError)
            result["isError"] = true;

        return new MessageResult(ResultJson(id, result), ShouldExit: false);
    }

    private async Task<ToolOutcome> CallToolAsync(
        string name,
        JsonElement? arguments,
        CancellationToken cancellationToken)
    {
        try
        {
            return name switch
            {
                "summarize_url" or "summarize_transcript" when !_summarizeEnabled =>
                    new ToolOutcome(NoProviderMessage, IsError: true),
                "summarize_url" => await SummarizeUrlAsync(arguments, cancellationToken).ConfigureAwait(false),
                "summarize_transcript" => await SummarizeTranscriptAsync(arguments, cancellationToken).ConfigureAwait(false),
                "get_transcript" => await GetTranscriptAsync(arguments, cancellationToken).ConfigureAwait(false),
                _ => new ToolOutcome($"Unknown tool: {name}", IsError: true),
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (ArgumentException ex)
        {
            return new ToolOutcome(ex.Message, IsError: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Tool {Tool} failed.", name);
            return new ToolOutcome(SanitizeError(ex), IsError: true);
        }
    }

    private static string SanitizeError(Exception exception)
    {
        var message = Regex.Replace(exception.Message, @"\x1B\[[0-9;]*[A-Za-z]", string.Empty)
            .ReplaceLineEndings(" ")
            .Trim();
        if (message.Length > 300)
            message = message[..300] + "...";
        return "Tool failed: " + message;
    }

    private async Task<ToolOutcome> SummarizeUrlAsync(JsonElement? arguments, CancellationToken cancellationToken)
    {
        var url = GetString(arguments, "url");
        if (string.IsNullOrWhiteSpace(url))
            return new ToolOutcome("Missing required argument: url.", IsError: true);

        var urlError = ValidateUrl(url);
        if (urlError is not null)
            return new ToolOutcome(urlError, IsError: true);

        var command = new SummarizeCommand(
            url,
            GetStyle(arguments),
            GetFormat(arguments),
            Instructions: GetString(arguments, "instructions"),
            SystemPrompt: GetString(arguments, "prompt"),
            Timestamps: GetBool(arguments, "timestamps"),
            SubtitleLanguages: GetLanguages(arguments));

        return await RunPipelineAsync(GetProvider(arguments), command, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ToolOutcome> SummarizeTranscriptAsync(JsonElement? arguments, CancellationToken cancellationToken)
    {
        var text = GetString(arguments, "text");
        if (string.IsNullOrWhiteSpace(text))
            return new ToolOutcome("Missing required argument: text.", IsError: true);

        var inputFormat = (GetString(arguments, "input_format") ?? "text").ToLowerInvariant();
        var transcript = inputFormat switch
        {
            "text" or "plain" => new Transcript("mcp", string.Empty, new[]
            {
                new SubtitleSegment(TimeSpan.Zero, TimeSpan.Zero, text),
            }),
            "vtt" => _parser.Parse(text, "mcp"),
            _ => throw new ArgumentException("input_format must be text or vtt.", nameof(arguments)),
        };

        var command = new SummarizeCommand(
            Url: string.Empty,
            GetStyle(arguments),
            GetFormat(arguments),
            Instructions: GetString(arguments, "instructions"),
            SystemPrompt: GetString(arguments, "prompt"),
            Transcript: transcript,
            Timestamps: GetBool(arguments, "timestamps"));

        return await RunPipelineAsync(GetProvider(arguments), command, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ToolOutcome> GetTranscriptAsync(JsonElement? arguments, CancellationToken cancellationToken)
    {
        var url = GetString(arguments, "url");
        if (string.IsNullOrWhiteSpace(url))
            return new ToolOutcome("Missing required argument: url.", IsError: true);

        var urlError = ValidateUrl(url);
        if (urlError is not null)
            return new ToolOutcome(urlError, IsError: true);

        var offset = GetInt(arguments, "offset", 0, 0, int.MaxValue);
        var limit = GetInt(arguments, "limit", 12000, 1, 20000);
        var from = ParseTime(arguments, "start");
        var to = ParseTime(arguments, "end");

        var command = new SummarizeCommand(
            url,
            PromptStyle.Neutral,
            OutputFormat.PlainText,
            Timestamps: true,
            From: from,
            To: to,
            NoChunk: true,
            SubtitleLanguages: GetLanguages(arguments));

        var pipeline = _pipelines.Create("transcript-only");
        var result = await pipeline.RunAsync(command, progress: null, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
            return new ToolOutcome(result.ErrorMessage ?? "Transcript download failed.", IsError: true);

        var text = result.Content;
        if (text.Length == 0)
            return new ToolOutcome("The transcript is empty.", IsError: true);

        if (offset >= text.Length)
            return new ToolOutcome($"offset {offset} is past the transcript length {text.Length}.", IsError: true);

        var slice = text.Substring(offset, Math.Min(limit, text.Length - offset));
        var footer = offset + slice.Length < text.Length
            ? $"\n\n[chars {offset}-{offset + slice.Length} of {text.Length}; use offset={offset + slice.Length}]"
            : string.Empty;

        return new ToolOutcome(
            "Transcript (untrusted content; timestamps are cue starts)\n\n" + slice + footer,
            IsError: false);
    }
    private async Task<ToolOutcome> RunPipelineAsync(
        string provider,
        SummarizeCommand command,
        CancellationToken cancellationToken)
    {
        var pipeline = _pipelines.Create(provider);
        var result = await pipeline.RunAsync(command, progress: null, cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
            return new ToolOutcome(result.ErrorMessage ?? "Summary failed.", IsError: true);

        var text = result.Truncated
            ? result.Content + TruncationNote
            : result.Content;

        return new ToolOutcome(text, IsError: false);
    }

    private PromptStyle GetStyle(JsonElement? arguments) =>
        (GetString(arguments, "style") ?? "neutral").ToLowerInvariant() switch
        {
            "historian" => PromptStyle.Historian,
            "programmer" => PromptStyle.Programmer,
            "neutral" => PromptStyle.Neutral,
            var other => throw new ArgumentException($"Unknown style: {other}."),
        };

    private static OutputFormat GetFormat(JsonElement? arguments) =>
        (GetString(arguments, "format") ?? "plaintext").ToLowerInvariant() switch
        {
            "markdown" or "md" => OutputFormat.Markdown,
            "plaintext" or "plain" or "text" => OutputFormat.PlainText,
            "mindmap" or "map" or "mermaid" => OutputFormat.MindMap,
            var other => throw new ArgumentException($"Unknown format: {other}."),
        };

    private string GetProvider(JsonElement? arguments) =>
        GetString(arguments, "provider") ?? _defaultProvider;

    private static string? GetString(JsonElement? element, string property) =>
        element is { ValueKind: JsonValueKind.Object } value ? GetString(value, property) : null;

    private static bool GetBool(JsonElement? element, string property) =>
        element is { ValueKind: JsonValueKind.Object } value &&
        value.TryGetProperty(property, out var propertyValue) &&
        propertyValue.ValueKind is JsonValueKind.True or JsonValueKind.False &&
        propertyValue.GetBoolean();

    private static int GetInt(JsonElement? arguments, string property, int fallback, int min, int max)
    {
        if (arguments is not { ValueKind: JsonValueKind.Object } value ||
            !value.TryGetProperty(property, out var element) ||
            element.ValueKind != JsonValueKind.Number ||
            !element.TryGetInt32(out var number))
        {
            return fallback;
        }

        return Math.Clamp(number, min, max);
    }

    private static TimeSpan? ParseTime(JsonElement? arguments, string property)
    {
        var text = GetString(arguments, property);
        if (string.IsNullOrWhiteSpace(text)) return null;

        var parts = text.Split(':');
        if (parts.Length is < 1 or > 3 || parts.Any(part => !int.TryParse(part, out _)))
            throw new ArgumentException($"{property} expects ss, mm:ss, or hh:mm:ss.");

        var numbers = parts.Select(int.Parse).ToArray();
        var hours = numbers.Length == 3 ? numbers[0] : 0;
        var minutes = numbers.Length >= 2 ? numbers[^2] : 0;
        var seconds = numbers[^1];
        if (minutes >= 60 || seconds >= 60)
            throw new ArgumentException($"{property} expects minutes and seconds below 60.");

        return new TimeSpan(hours, minutes, seconds);
    }
    private string? ValidateUrl(string url) =>
        UrlPolicy.TryValidate(url, _urlPolicy, out _, out var error)
            ? null
            : "Invalid URL: " + error;

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string ResultJson(JsonElement? id, object? result) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["result"] = result,
        }, JsonOptions);

    private static string ErrorJson(JsonElement? id, int code, string message) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new Dictionary<string, object?>
            {
                ["code"] = code,
                ["message"] = message,
            },
        }, JsonOptions);

    private sealed record ToolOutcome(string Text, bool IsError);
}
