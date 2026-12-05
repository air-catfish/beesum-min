# API providers

Keys are read from environment variables. Passing one as an argument puts it in
your shell history and in the process list.

| `--provider` | API | Key variable | Default endpoint |
| --- | --- | --- | --- |
| `openai` | OpenAI-compatible | `OPENAI_API_KEY` | `https://api.openai.com` |
| `anthropic` (alias `claude`) | Anthropic Messages | `ANTHROPIC_API_KEY` | `https://api.anthropic.com` |
| `gemini` (alias `google`) | Google Gemini | `GEMINI_API_KEY` or `GOOGLE_API_KEY` | Google Generative Language |

The OpenAI-compatible one is the lowest common denominator. It works with
OpenAI, OpenRouter, Groq, Together, LM Studio, llama.cpp server, and anything
else that serves `/v1/chat/completions`.

```powershell
$env:OPENAI_API_KEY = "sk-..."
beesum-min "https://www.youtube.com/watch?v=..." --provider openai
```

`--api-url`, `--api-model`, and `--api-key-env` point the selected provider
somewhere else:

```powershell
# OpenRouter
$env:OPENROUTER_API_KEY = "sk-or-..."
beesum-min "..." --provider openai `
  --api-url https://openrouter.ai/api `
  --api-model anthropic/claude-sonnet-4-5 `
  --api-key-env OPENROUTER_API_KEY

# LM Studio locally, no key
beesum-min "..." --provider openai `
  --api-url http://localhost:1234 `
  --api-model qwen2.5-7b-instruct
```

`--max-tokens` is used by Anthropic (required) and Gemini
(`maxOutputTokens`).

## Retries

Three attempts on HTTP 429 and 5xx, `Retry-After` honored up to five seconds,
two-minute timeout per request, cancellation passed through.

## Errors

| Situation | Output |
| --- | --- |
| Key variable unset | `No API key for <provider>` and exit code `2` |
| Key rejected | `invalid API key` |
| Still rate limited after retries | `rate limited; retry later` |
| Wrong model name | the provider's HTTP error, truncated to 300 chars |
| Prompt blocked (Gemini) | `Prompt blocked: <reason>` |

With `--json` the text is in `errorMessage` and the exit code is `1`.

## From the library

```csharp
services.AddBeesum(o =>
{
    o.LlmProviderId = "anthropic";
    o.AnthropicModel = "claude-sonnet-4-5";
    o.AnthropicApiKeyProvider = _ =>
        Task.FromResult(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"));
    o.MaxOutputTokens = 2048;
});
```

Built-in providers are internal. Configure them through options; do not
construct them. A new backend is in [Adding a provider](adding-a-provider.md).

Cloud providers see the transcript. `transcript-only` and `ollama` do not send
it anywhere. Model names and prices change; the defaults are a starting point.
