# Embedding Beesum.Core

`Beesum.Core` is the library behind the `beesum-min` CLI and the `beesum-mcp`
server. Use it when you want the same WebVTT cleanup, yt-dlp subtitle download,
and LLM summarization inside your own .NET application.

There are two ways in:

* **`BeesumClient`** — a small facade for "transcript or summary in one call".
  This is the shortest path and the one the sample uses.
* **Dependency injection (`AddBeesum`)** — the full surface for custom
  providers, logging, storage, and test doubles. The facade is built on top of
  it, so you can move between the two without rewriting anything.

The library targets .NET 10 and follows `0.x` versioning: the public API may
still change between minor releases. Pin an exact package version if that
matters to you.

## 1. Install

```powershell
dotnet add package Beesum.Core
```

For tests, add the in-memory doubles too:

```powershell
dotnet add package Beesum.Testing
```

Both packages are published to nuget.org and to GitHub Packages with the same
version as the `beesum-min` and `beesum-mcp` tools. If you need an unreleased
commit, reference the projects from source instead:

```xml
<ItemGroup>
  <ProjectReference Include="..\..\src\Beesum.Core\Beesum.Core.csproj" />
  <!-- in test projects -->
  <ProjectReference Include="..\..\src\Beesum.Testing\Beesum.Testing.csproj" />
</ItemGroup>
```

## 2. Quick start: transcript or summary in one call

```csharp
using Beesum.Core;
using Beesum.Core.Models;

// A private DI container is created and disposed by the client.
await using var client = BeesumClient.Create(options =>
{
    // No LLM is required for a transcript, so keep the sample offline.
    options.OllamaBaseUrl = null;
});

var transcript = await client.GetTranscriptAsync(
    "https://www.youtube.com/watch?v=...",
    timestamps: true,
    cancellationToken: cancellationToken);

if (!transcript.IsSuccess)
{
    Console.Error.WriteLine(transcript.ErrorMessage);
    return;
}

Console.WriteLine(transcript.Content);
```

`GetTranscriptAsync` downloads subtitles (or reads a local `.vtt`), cleans them,
and returns the text with the built-in `transcript-only` provider. It never
calls an LLM.

`SummarizeAsync` goes through the provider configured in
`BeesumOptions.LlmProviderId`:

```csharp
await using var client = BeesumClient.Create(options =>
{
    options.LlmProviderId = "ollama";
    options.OllamaModel = "llama3.2";
});

var summary = await client.SummarizeAsync(
    "https://www.ted.com/talks/...",
    PromptStyle.Programmer,
    OutputFormat.Markdown,
    instructions: "Five bullet points plus one takeaway.",
    cancellationToken: cancellationToken);

Console.WriteLine(summary.IsSuccess ? summary.Content : summary.ErrorMessage);
```

Both methods have file-based siblings for offline work:

```csharp
var transcript = await client.GetTranscriptFromFileAsync("captions.vtt");
var summary = await client.SummarizeFileAsync("captions.vtt");
```

The runnable, no-keys sample is
[`samples/01-quick-start`](https://github.com/air-catfish/beesum-min/tree/main/samples/01-quick-start).
It uses a local WebVTT file, so it works without yt-dlp, network access, or an
API key:

```powershell
dotnet run --project samples/01-quick-start -- samples/demo/smoke.vtt
```

## 3. Configure the client

`BeesumClient.Create(Action<BeesumOptions>)` accepts the same options as
`AddBeesum`:

| Property | Default | Purpose |
| --- | --- | --- |
| `YtDlpPath` | `null` | Explicit yt-dlp path; `null` auto-detects settings → `tools/` → `PATH`. |
| `OllamaBaseUrl` | `http://localhost:11434` | Ollama URL; `null`/empty disables the provider. |
| `OllamaModel` | `llama3.2` | Ollama model name. |
| `OllamaContextTokens` | `8192` | `num_ctx` sent to Ollama; never below `ChunkTokens` + 2048. |
| `OpenAiBaseUrl` | `null` | OpenAI-compatible URL; `null`/empty disables the provider. |
| `OpenAiModel` | `gpt-4o-mini` | OpenAI-compatible model name. |
| `OpenAiApiKeyProvider` | `null` | API-key callback; `null` reads `openai.apiKey` from `ISecretStore`. |
| `AnthropicBaseUrl` | `null` | Anthropic URL; `null`/empty disables the provider. |
| `AnthropicModel` | `claude-sonnet-4-5` | Anthropic model name. |
| `AnthropicApiKeyProvider` | `null` | API-key callback; `null` reads `anthropic.apiKey` from `ISecretStore`. |
| `GeminiBaseUrl` | `null` | Gemini URL, e.g. `https://generativelanguage.googleapis.com`; `null`/empty disables it. |
| `GeminiModel` | `gemini-2.5-flash` | Gemini model name. |
| `GeminiApiKeyProvider` | `null` | API-key callback; `null` reads `gemini.apiKey` from `ISecretStore`. |
| `MaxOutputTokens` | `1024` | Output limit for providers that require one (Anthropic, Gemini). |
| `LlmProviderId` | `transcript-only` | Provider used by `SummarizeAsync` and `ISummarizerPipeline`. |
| `SubtitlesDirectory` | `null` | Staging root for downloads; each call gets a private subdirectory that is cleaned up. `null` uses the system temp directory. |
| `StorageRoot` | platform default | Root for settings, secrets, cache, and history. |
| `YtDlpExtraArgs` | empty | Extra arguments for every yt-dlp call (`--proxy`, cookies, ...). |
| `SubtitleLanguages` | `en` | yt-dlp `--sub-langs` selectors, in preference order. |
| `ChunkLongTranscripts` | `true` | Split transcripts over `ChunkTokens` and combine partial summaries. |
| `ChunkTokens` | `6000` | Approximate input budget per chunk. |

The container structure (which providers exist, where yt-dlp comes from) is
decided at registration time. Mutating the options object afterwards does not
re-register services.

## 4. Dependency injection: the full path

Use DI when you need custom providers, logging, a shared container with the
rest of your application, or the test doubles.

```csharp
using Beesum.Core.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddBeesum(options =>
{
    options.LlmProviderId = "ollama";
    options.OllamaModel = "llama3.2";
});

await using var provider = services.BuildServiceProvider();
var pipeline = provider.GetRequiredService<ISummarizerPipeline>();
```

`AddBeesum` registers contracts and their default implementations and exposes
the same values as `IOptions<BeesumOptions>`:

```csharp
var options = provider.GetRequiredService<IOptions<BeesumOptions>>().Value;
```

The facade can wrap an existing container, so both styles compose:

```csharp
await using var client = new BeesumClient(provider);
```

The client does not dispose a provider passed to its constructor; you keep
ownership. `client.Services` exposes the underlying `IServiceProvider` for
advanced scenarios.

### Which provider does each call use?

| Entry point | Provider |
| --- | --- |
| `BeesumClient.SummarizeAsync` / `SummarizeFileAsync` | `BeesumOptions.LlmProviderId` (or whatever `ISummarizerPipeline` was configured with). |
| `BeesumClient.GetTranscriptAsync` / `GetTranscriptFromFileAsync` | Always the built-in `transcript-only` provider. |
| `ISummarizerPipelineFactory.Create(id)` | The provider registered under `id`, chosen at run time. |

`ISummarizerPipelineFactory` is useful for a UI dropdown or a batch job with
mixed settings:

```csharp
var factory = provider.GetRequiredService<ISummarizerPipelineFactory>();
var ollama = factory.Create("ollama");
var result = await ollama.RunAsync(command, cancellationToken: ct);
```

Unknown ids fail inside `RunAsync` with a descriptive `SummaryResult` error
rather than throwing.

## 5. Full control with `SummarizeCommand`

Both facade methods that end in `Async(SummarizeCommand, ...)` accept the same
request object as the pipeline. Use it for clipping, language selection, saved
files, progress, or a pre-parsed transcript:

```csharp
var result = await client.SummarizeAsync(
    new SummarizeCommand(
        Url: "https://www.youtube.com/watch?v=...",
        PromptStyle.Historian,
        OutputFormat.Markdown,
        Instructions: "Keep names and numbers.",
        Timestamps: true,
        From: TimeSpan.FromMinutes(2),
        To: TimeSpan.FromMinutes(8),
        SaveTranscriptPath: "notes/transcript.txt",
        SubtitleLanguages: new[] { "ru", "en" }),
    cancellationToken: cancellationToken);
```

`SummarizeCommand` fields:

| Field | Meaning |
| --- | --- |
| `Url` | Site URL; ignored when `LocalVttPath` or `Transcript` is set. |
| `Style` / `Format` | Prompt style and output format. |
| `LocalVttPath` | Parse a local file instead of downloading. |
| `Transcript` | Pre-parsed transcript; skips download and parsing. |
| `Instructions` | Appended to the built system prompt. |
| `SystemPrompt` | Full prompt override; wins over style and format. |
| `Timestamps` | Use `[hh:mm:ss]` cue markers in prompts and transcript output. |
| `From` / `To` | Clip the transcript before summarizing. |
| `SaveVttPath` | Copy the full subtitle document to this path. |
| `SaveTranscriptPath` | Write the clipped transcript to this path. |
| `NoChunk` | Disable map-reduce chunking for this call. |
| `SubtitleLanguages` | Per-call language selectors, e.g. `ru` or `ru,en`. |

For a transcript from a local file with clipping, `GetTranscriptAsync(command)`
is the matching transcript-only overload. `Style` and `Format` are ignored in
that mode.

## 6. Results and error handling

`SummaryResult` is the single result type for the facade and the pipeline:

| Member | Meaning |
| --- | --- |
| `IsSuccess` | Whether a transcript or summary was produced. |
| `Content` | Text, or empty on failure. |
| `ProviderId` | Provider that produced the result; `null` if the pipeline failed before invoking one. |
| `ErrorMessage` | Human-readable failure reason on failure. |
| `ModelName` | Model reported by the provider, when known. |
| `Usage` | `TokenUsage` (prompt/completion/total), when the backend reports it. |
| `Duration` | Time spent in the provider call. |
| `Truncated` | The provider hit its output limit or the prompt did not fit the context window. |
| `Language` | Subtitle language tag that was used, when known. |
| `Stats` | Raw-versus-cleaned measurements and token estimates. |

Expected failures come back as `IsSuccess == false` with a message:

* missing local file, no subtitles, unsupported URL;
* yt-dlp not installed or a download error;
* HTTP errors, timeouts, or malformed provider responses;
* an unknown `LlmProviderId`.

Do not wrap these in `try/catch`; check `IsSuccess`:

```csharp
var result = await client.SummarizeAsync(url, cancellationToken: ct);
if (!result.IsSuccess)
{
    logger.LogWarning("Summarize failed: {Error}", result.ErrorMessage);
    return;
}

if (result.Truncated)
{
    logger.LogWarning("The summary may be incomplete (output limit).");
}
```

Exceptions are reserved for programming errors and cancellation:

* `ArgumentException` — a facade URL/path argument is blank.
* `ArgumentNullException` — a command argument is `null`.
* `OperationCanceledException` — the supplied token was cancelled.

## 7. Progress

Stages are reported in order: `Starting`, `Downloading`, `Parsing`,
`Summarizing`, `Completed` (plus `Chunking` for long transcripts). `Completed`
fires only on success.

```csharp
var progress = new Progress<PipelineStage>(stage => Console.WriteLine(stage));
var result = await client.SummarizeAsync(command, progress, cancellationToken);
```

`IProgress<T>` callbacks may run on the captured synchronization context; pass
a synchronous implementation in tests if order matters.

## 8. Cancellation

Every facade overload takes a `CancellationToken`. It reaches the yt-dlp
process, the subtitle parser, and the provider HTTP calls. Cancellation
propagates as `OperationCanceledException`; nothing swallows it.

```csharp
using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));

try
{
    var result = await client.SummarizeAsync(url, cancellationToken: cts.Token);
    // ...
}
catch (OperationCanceledException) when (cts.IsCancellationRequested)
{
    // The caller (or the timeout) cancelled the work.
}
```

Cancelling a long chunked summary stops between chunks; an in-flight provider
request is cancelled through the token it receives, and the retry delay also
observes the token. A provider that ignores its token cannot be interrupted.

## 9. Concurrency and lifetimes

`BeesumCore` services are singletons and stateless per request, so one client
or one container can serve independent calls concurrently:

```csharp
var results = await Task.WhenAll(
    urls.Select(url => client.GetTranscriptAsync(url, cancellationToken: ct)));
```

There is no library-imposed cap — bound concurrency yourself to respect the
provider or site:

```csharp
await Parallel.ForEachAsync(
    urls,
    new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct },
    async (url, token) =>
    {
        var transcript = await client.GetTranscriptAsync(url, cancellationToken: token);
        // ...
    });
```

For context, the HTTP MCP transport in `beesum-mcp` accepts up to **16
concurrent requests**; the pipeline itself does not serialize them. Ollama and
cloud backends have their own limits, and yt-dlp downloads hit the remote site,
so a small degree of parallelism is usually kinder.

A `BeesumClient` created with `Create` owns its container and disposes it with
`await using`. A client created with `new BeesumClient(provider)` never
disposes the provider you passed in — dispose that provider yourself.

## 10. Custom providers

Implement `ILlmProvider`, register it after `AddBeesum`, and point
`LlmProviderId` or `ISummarizerPipelineFactory.Create` at its `Id`:

```csharp
public sealed class MyProvider : ILlmProvider
{
    public string Id => "my-backend";
    public string DisplayName => "My Backend";

    public Task<LlmAvailability> ProbeAsync(CancellationToken ct = default) =>
        Task.FromResult(new LlmAvailability(true));

    public async Task<SummaryResult> SummarizeAsync(
        SummaryRequest request,
        CancellationToken ct = default)
    {
        var prompt = LlmPrompts.BuildSystemPrompt(request);
        var text = await _backend.CompleteAsync(prompt, request.Transcript.ToPlainText(), ct);
        return new SummaryResult(true, text, Id);
    }
}

services.AddBeesum(options =>
{
    options.LlmProviderId = "my-backend";
    options.OllamaBaseUrl = null;
});
services.AddSingleton<ILlmProvider>(sp => new MyProvider());

await using var provider = services.BuildServiceProvider();
await using var client = new BeesumClient(provider);
```

Return failures as `SummaryResult(false, ..., error)`; do not throw for
expected network errors. Fill `ModelName`, `Usage`, and `Duration` when your
backend reports them. See
[Adding an LLM provider](https://github.com/air-catfish/beesum-min/blob/main/docs/adding-a-provider.md)
for a full HTTP walkthrough, prompt rules, and a test checklist.

Built-in implementations are internal; register and select them through DI.
`TranscriptOnlyLlmProvider` is public because it is useful on its own.

## 11. Testing with Beesum.Testing

`Beesum.Testing` replaces storage, yt-dlp, the parser, the process runner, and
providers with in-memory doubles. Tests need no disk, network, yt-dlp, or
Ollama:

```csharp
using Beesum.Core.Abstractions;
using Beesum.Core.DependencyInjection;
using Beesum.Core.Models;
using Beesum.Testing;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddBeesum(options =>
{
    options.OllamaBaseUrl = null;
    options.LlmProviderId = "fake";
});
services.AddBeesumTesting();

// AddBeesumTesting() registers a single InMemoryLlmProvider with id
// "transcript-only"; register a different id (or replace that one) and point
// LlmProviderId at it.
var fake = new InMemoryLlmProvider("fake")
{
    Result = new SummaryResult(true, "test summary", "fake"),
};
services.AddSingleton<ILlmProvider>(fake);

// InMemorySubtitleParser returns this transcript for any file.
services.AddSingleton<ISubtitleParser>(new InMemorySubtitleParser
{
    ParseResult = new Transcript("abc", "en", new[]
    {
        new SubtitleSegment(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Hi"),
    }),
});

await using var provider = services.BuildServiceProvider();
await using var client = new BeesumClient(provider);
```

Then assert on the recorded requests:

```csharp
var result = await client.SummarizeFileAsync("captions.vtt");
Assert.Equal("test summary", result.Content);
Assert.Equal(1, fake.SummarizeCallCount);
Assert.Equal(PromptStyle.Neutral, Assert.Single(fake.Requests).Style);
```

The included doubles are:

* `InMemorySettingsStore`, `InMemorySecretStore`, `InMemoryTranscriptCache`,
  `InMemorySummaryHistory`;
* `InMemoryYtDlpService`, `InMemoryYtDlpPathResolver`, `InMemorySubtitleParser`;
* `InMemoryProcessRunner` (records the exact argument list);
* `InMemoryLlmProvider`;
* `InMemoryHttpMessageHandler`, `InMemoryHttpClientFactory`.

The repository tests for the facade live in
`tests/Beesum.Core.Tests/Client/BeesumClientTests.cs`, and the sample is
covered by `tests/Beesum.Samples.Tests`.

## 12. Logging

Core services accept `ILogger<T>` and default to `NullLogger`. Register logging
before building the provider:

```csharp
services.AddLogging(builder => builder.AddConsole());
```

No transcript content, API keys, or cookies are logged. `BeesumClient.Create`
does not register logging; build a container yourself if you want logs.

## 13. Storage

The default root is `%APPDATA%\Beesum` on Windows and `~/.config/Beesum`
elsewhere. It contains `settings.json`, `secrets.dat`, `transcripts/`, and
`history.jsonl`. The pipeline consumes only the `ytdlp.path` setting; the cache
and history contracts exist for hosts to use.

`DpapiSecretStore` uses DPAPI on Windows; on other platforms it stores secrets
in plain files in the same directory, so keep that path private. Set
`StorageRoot` to redirect everything.

## 14. Where to go next

* [Quick-start sample](https://github.com/air-catfish/beesum-min/tree/main/samples/01-quick-start)
* [Adding an LLM provider](https://github.com/air-catfish/beesum-min/blob/main/docs/adding-a-provider.md)
* [Chunking](chunking.md) — how long transcripts are split and combined
* [Packages and releases](packaging.md)
