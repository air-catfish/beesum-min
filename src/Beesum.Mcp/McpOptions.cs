using Beesum.Core;
using Beesum.Core.Llm;
using Beesum.Core.Net;

namespace Beesum.Mcp;

/// <summary>Environment-driven configuration for the MCP server.</summary>
internal static class McpOptions
{
    public static string DefaultProvider
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("BEESUM_PROVIDER");
            return string.IsNullOrWhiteSpace(configured)
                ? ProviderIds.TranscriptOnly
                : ProviderIds.Normalize(configured);
        }
    }

    /// <summary>
    /// URL policy for tool arguments. Tool calls are model-controlled, so loopback,
    /// private networks and local host names are blocked unless
    /// <c>BEESUM_ALLOW_PRIVATE_URLS=1</c> explicitly opts in.
    /// </summary>
    public static UrlPolicyOptions UrlPolicy =>
        AllowPrivateUrls ? UrlPolicyOptions.LocalUser : UrlPolicyOptions.UntrustedClient;

    private static bool AllowPrivateUrls =>
        Env("BEESUM_ALLOW_PRIVATE_URLS") is { } value &&
        (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase));

    public static void Configure(BeesumOptions options)
    {
        options.LlmProviderId = DefaultProvider;

        options.OllamaBaseUrl = Env("BEESUM_OLLAMA_URL") ?? "http://localhost:11434";
        options.OllamaModel = Env("BEESUM_OLLAMA_MODEL") ?? "llama3.2";

        if (int.TryParse(Env("BEESUM_OLLAMA_NUM_CTX"), out var numCtx) && numCtx > 0)
            options.OllamaContextTokens = numCtx;

        if (int.TryParse(Env("BEESUM_MAX_TOKENS"), out var maxTokens) && maxTokens > 0)
            options.MaxOutputTokens = maxTokens;

        var openAiKey = Env("OPENAI_API_KEY");
        if (openAiKey is not null)
        {
            options.OpenAiBaseUrl = Env("BEESUM_OPENAI_URL") ?? "https://api.openai.com";
            options.OpenAiModel = Env("BEESUM_OPENAI_MODEL") ?? "gpt-4o-mini";
            options.OpenAiApiKeyProvider = _ => Task.FromResult<string?>(openAiKey);
        }

        var anthropicKey = Env("ANTHROPIC_API_KEY");
        if (anthropicKey is not null)
        {
            options.AnthropicBaseUrl = Env("BEESUM_ANTHROPIC_URL") ?? "https://api.anthropic.com";
            options.AnthropicModel = Env("BEESUM_ANTHROPIC_MODEL") ?? "claude-sonnet-4-5";
            options.AnthropicApiKeyProvider = _ => Task.FromResult<string?>(anthropicKey);
        }

        var geminiKey = Env("GEMINI_API_KEY") ?? Env("GOOGLE_API_KEY");
        if (geminiKey is not null)
        {
            options.GeminiBaseUrl = Env("BEESUM_GEMINI_URL") ?? "https://generativelanguage.googleapis.com";
            options.GeminiModel = Env("BEESUM_GEMINI_MODEL") ?? "gemini-2.5-flash";
            options.GeminiApiKeyProvider = _ => Task.FromResult<string?>(geminiKey);
        }

        var proxy = Env("BEESUM_PROXY");
        if (proxy is not null)
        {
            options.YtDlpExtraArgs.Add("--proxy");
            options.YtDlpExtraArgs.Add(proxy);
        }

        var languages = Env("BEESUM_SUB_LANGS");
        if (languages is not null)
        {
            options.SubtitleLanguages.Clear();
            foreach (var language in languages.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                options.SubtitleLanguages.Add(language);
        }
    }

    private static string? Env(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
}
