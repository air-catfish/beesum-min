# Beesum.Core

Local-first transcript extraction and summarization core for .NET 10.

Beesum.Core downloads subtitles with [yt-dlp](https://github.com/yt-dlp/yt-dlp) from
any site it supports (YouTube, Vimeo, TED, Twitch, ...), parses and cleans
WebVTT (including YouTube auto-generated rolling captions), and summarizes the
transcript with a local LLM or without an LLM at all. It ships no UI and makes no
network calls during DI registration or startup.

## Install

```powershell
dotnet add package Beesum.Core
```

## Quick start

```csharp
using Beesum.Core;

await using var client = BeesumClient.Create(options => options.OllamaBaseUrl = null);

var transcript = await client.GetTranscriptAsync(
    "https://www.youtube.com/watch?v=...",
    cancellationToken: cancellationToken);

Console.WriteLine(transcript.IsSuccess ? transcript.Content : transcript.ErrorMessage);
```

No API key is needed for a transcript. For a summary, configure a provider and
call `SummarizeAsync`:

```csharp
await using var client = BeesumClient.Create(options =>
{
    options.LlmProviderId = "ollama";
    options.OllamaModel = "llama3.2";
});

var summary = await client.SummarizeAsync(url, cancellationToken: cancellationToken);
```

The same client works with an existing dependency-injection container:

```csharp
await using var client = new BeesumClient(provider);
```

## Features

* WebVTT parser for manual and auto-generated captions, including the rolling-window
  format and inline styling.
* yt-dlp integration with proxy, cookies, and JS-runtime passthrough.
* `BeesumClient` facade plus the full DI surface (`AddBeesum`).
* `ILlmProvider` extension point with built-in `transcript-only`, Ollama,
  OpenAI-compatible, Anthropic, and Gemini providers.
* `ISummarizerPipelineFactory` for choosing a provider at run time.
* Optional `ILogger<T>` integration; no-op logging when logging is not configured.
* `Beesum.Testing` package with in-memory doubles for hermetic tests.

## Documentation

See [docs/embedding.md](https://github.com/air-catfish/beesum-min/blob/main/docs/embedding.md)
and [docs/adding-a-provider.md](https://github.com/air-catfish/beesum-min/blob/main/docs/adding-a-provider.md).

## License

MIT.
