# Library

`Beesum.Core` is the library behind the CLI and the MCP server. Same cleanup,
same pipeline, from your own .NET code.

```powershell
dotnet add package Beesum.Core
dotnet add package Beesum.Testing   # tests only
```

Targets .NET 10. Versioning is `0.x`, so a minor release can change the API. Pin
a version if that matters.

## One call

```csharp
using Beesum.Core;
using Beesum.Core.Models;

await using var client = BeesumClient.Create(o =>
{
    o.LlmProviderId = "ollama";
    o.OllamaModel = "gemma3:4b";
});

var result = await client.SummarizeAsync(
    "https://www.youtube.com/watch?v=...",
    PromptStyle.Historian,
    OutputFormat.Markdown,
    cancellationToken: ct);

if (!result.IsSuccess)
{
    Console.Error.WriteLine(result.ErrorMessage);
    return;
}

Console.WriteLine(result.Content);
```

`GetTranscriptAsync` returns the cleaned text with the built-in
`transcript-only` provider and never calls a model. `GetTranscriptFromFileAsync`
and `SummarizeFileAsync` do the same for a local `.vtt`, so the whole path works
offline.

`BeesumClient.Create` owns a private container and disposes it with
`await using`. To share your application's container, build it yourself and pass
it: `new BeesumClient(provider)`. The client then leaves disposal to you.

## Options

| Property | Default | Purpose |
| --- | --- | --- |
| `LlmProviderId` | `transcript-only` | Provider used by `SummarizeAsync` |
| `OllamaBaseUrl` | `http://localhost:11434` | Ollama endpoint; `null` disables it |
| `OllamaModel` | `llama3.2` | Ollama model |
| `OllamaContextTokens` | `8192` | `num_ctx`; never below `ChunkTokens` + 2048 |
| `OpenAiBaseUrl`, `OpenAiModel`, `OpenAiApiKeyProvider` | `null`, `gpt-4o-mini` | OpenAI-compatible backend |
| `AnthropicBaseUrl`, `AnthropicModel` | `null`, `claude-sonnet-4-5` | Anthropic |
| `GeminiBaseUrl`, `GeminiModel` | `null`, `gemini-2.5-flash` | Gemini |
| `MaxOutputTokens` | `1024` | Output limit for providers that need one |
| `SubtitleLanguages` | `en` | yt-dlp language selectors |
| `ChunkLongTranscripts`, `ChunkTokens` | `true`, `6000` | Map-reduce chunking |
| `YtDlpPath`, `YtDlpExtraArgs` | `null`, empty | yt-dlp discovery and extra arguments |
| `StorageRoot`, `SubtitlesDirectory` | platform default, temp | Settings, secrets, and download staging |

The container is built at registration time. Changing the options object later
does not re-register services.

## Dependency injection

```csharp
services.AddBeesum(o => o.LlmProviderId = "ollama");
services.AddLogging(b => b.AddConsole());

await using var provider = services.BuildServiceProvider();
var pipeline = provider.GetRequiredService<ISummarizerPipeline>();
```

The options are also available as `IOptions<BeesumOptions>`. To pick a provider
per call instead of once, ask `ISummarizerPipelineFactory` for it:

```csharp
var factory = provider.GetRequiredService<ISummarizerPipelineFactory>();
var result = await factory.Create("gemini").RunAsync(command, cancellationToken: ct);
```

An unknown id comes back as a failed `SummaryResult`, not an exception.
`GetTranscriptAsync` always uses `transcript-only`; the other entry points use
`LlmProviderId`.

## Clipping and saving

The overloads that take a `SummarizeCommand` expose the CLI flags:

```csharp
var result = await client.SummarizeAsync(
    new SummarizeCommand(
        Url: "https://www.youtube.com/watch?v=...",
        PromptStyle.Historian,
        OutputFormat.Markdown,
        Timestamps: true,
        From: TimeSpan.FromMinutes(34),
        To: TimeSpan.FromMinutes(40),
        SaveVttPath: "lecture.vtt",
        SubtitleLanguages: new[] { "ru", "en" }),
    progress: null,
    cancellationToken: ct);
```

Other fields: `LocalVttPath`, `Transcript` (skip download and parsing),
`Instructions`, `SystemPrompt`, `SaveTranscriptPath`, `NoChunk`, `Style`,
`Format`.

## Results

One type for everything: `SummaryResult` with `IsSuccess`, `Content`,
`ProviderId`, `ErrorMessage`, `ModelName`, `Usage`, `Duration`, `Truncated`,
`Language`, and `Stats` (raw and cleaned sizes).

Expected failures are `IsSuccess == false` with a message: missing file, no
subtitles, yt-dlp missing, HTTP error, unknown provider. Check the flag, do not
wrap the call in `try/catch`. Exceptions are for blank arguments, `null`
commands, and cancellation.

`Truncated` means the provider hit its output limit or the prompt did not fit.

## Progress and cancellation

```csharp
var progress = new Progress<PipelineStage>(stage => Console.WriteLine(stage));
var result = await client.SummarizeAsync(command, progress, ct);
```

Stages: `Starting`, `Downloading`, `Parsing`, `Chunking`, `Summarizing`,
`Completed`. Every overload takes a `CancellationToken`, and cancellation
reaches yt-dlp and the provider call.

## Custom providers and tests

Implement `ILlmProvider`, register it after `AddBeesum`, and point
`LlmProviderId` at its `Id`. `LlmPrompts.BuildSystemPrompt(request)` builds the
style and format prompt for you. A full walkthrough is in
[Adding a provider](adding-a-provider.md).

`Beesum.Testing` swaps storage, yt-dlp, the parser, and providers for in-memory
doubles, so tests need no disk, network, or Ollama:

```csharp
services.AddBeesum(o => o.LlmProviderId = "fake");
services.AddBeesumTesting();
services.AddSingleton<ILlmProvider>(new InMemoryLlmProvider("fake"));

var client = new BeesumClient(provider);
var result = await client.SummarizeFileAsync("captions.vtt");
```

Also available: `InMemoryYtDlpService`, `InMemoryProcessRunner` (records the
argument list), `InMemorySubtitleParser`, `InMemoryHttpMessageHandler`,
`InMemoryHttpClientFactory`, and in-memory settings, secrets, cache, and
history.

## Storage

The default root is `%APPDATA%\Beesum` on Windows and `~/.config/Beesum`
elsewhere. It holds `settings.json`, `secrets.dat`, `transcripts/`, and
`history.jsonl`. The pipeline only reads the `ytdlp.path` setting. Windows uses
DPAPI for secrets; elsewhere the file is permission-protected, not encrypted.
Set `StorageRoot` to move all of it.

See [security](security.md) for the boundary.
