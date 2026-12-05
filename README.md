# beesum-min

<img src="docs/assets/brand/mark.png" alt="beesum-min" width="96">

[![CI](https://github.com/air-catfish/beesum-min/actions/workflows/ci.yml/badge.svg)](https://github.com/air-catfish/beesum-min/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/beesum-min.svg)](https://www.nuget.org/packages/beesum-min)
[![License: MIT](https://img.shields.io/badge/license-MIT-d71920.svg)](LICENSE)

Local-first CLI and MCP server for transcripts. `yt-dlp` downloads the subtitles,
beesum-min strips the WebVTT markup and the duplicate cues that YouTube adds
while the next line is being spoken, then hands the clean text to a model or to
your agent.

The cleanup is the product. On the bundled sample the transcript drops from
4,266 to 529 characters, 87.6% less. `transcript-only` is the default, so a
transcript run never touches an LLM; Ollama and cloud providers are opt-in.

## Quickstart

```bash
dotnet tool install -g beesum-min
beesum-min "https://www.youtube.com/watch?v=..." --timestamps
beesum-min "https://www.youtube.com/watch?v=..." --provider ollama --ollama-model gemma3:4b --format markdown
```

You need the .NET 10 runtime and `yt-dlp` in `PATH` or in `tools/` next to the
executable. `beesum-min doctor` checks both.

## Demo

<p align="center">
  <img src="docs/demos/quick-start.gif" alt="beesum-min quick start" width="720">
</p>

A real end-to-end run with `gemma3:4b`, including the token-savings table:
[gemma3.gif](docs/demos/gemma3.gif). Other captures live in
`docs/demos`: chunking, JSON output, stdin, custom prompts.

## Using it from your project

### MCP server

```json
{
  "mcpServers": {
    "beesum": {
      "command": "beesum-mcp",
      "env": {
        "BEESUM_PROVIDER": "ollama",
        "BEESUM_OLLAMA_MODEL": "gemma3:4b"
      }
    }
  }
}
```

Any MCP client gets `get_transcript`, and `summarize_url` once a provider is
set. Cleaning happens before the model, so you do not pay for `[Music]`, timing
tags, or the cues YouTube repeats. A typical auto-captioned VTT loses about 88%
of its characters. More in [MCP](docs/mcp.md).

### C# and .NET

```csharp
using Beesum.Core;

await using var client = BeesumClient.Create(o =>
{
    o.LlmProviderId = "ollama";
    o.OllamaModel = "gemma3:4b";
});

var result = await client.SummarizeAsync("https://www.youtube.com/watch?v=...");
if (!result.IsSuccess)
{
    Console.Error.WriteLine(result.ErrorMessage);
    return;
}

Console.WriteLine(result.Content);
```

`ILlmProvider` is the extension point for a new backend. See
[adding a provider](docs/adding-a-provider.md).

### Other languages

```bash
beesum-mcp --http --port 8787
```

Streamable HTTP on `/mcp`, no .NET runtime needed on the calling side. See
[interop](docs/interop.md).

## What it does

- Downloads subtitles from any `http(s)` site that yt-dlp supports, and reads
  local `.vtt` files for offline work.
- Removes markup, decodes HTML entities, drops the rolling-window duplicates.
- Clips by time with `--from` and `--to`, and writes `[hh:mm:ss]` markers with
  `--timestamps`.
- Splits long transcripts into chunks and combines the partial summaries.

## Install

```bash
dotnet tool install -g beesum-min
dotnet tool install -g beesum-mcp
```

Docker images: `ghcr.io/air-catfish/beesum-min:latest` and `:mcp`. Details in
[install](docs/install.md).

## Docs

[CLI](docs/cli.md) · [MCP](docs/mcp.md) · [C# library](docs/embedding.md) ·
[Chunking](docs/chunking.md) · [Benchmarks](docs/benchmarks.md) ·
[Security](SECURITY.md) · [Docs site](https://air-catfish.github.io/beesum-min/)

## Forking / modifying

Pipeline: `src/Beesum.Core/Pipeline/SummarizerPipeline.cs`. Provider wiring:
`src/Beesum.Core/DependencyInjection/ServiceCollectionExtensions.cs`, new
backends implement `ILlmProvider`. MCP tools: `src/Beesum.Mcp/McpServer.cs`.
Output formats: `src/Beesum.Core/Formatting/`.

## License

MIT. Uses `yt-dlp`; comply with the terms of the sites you use.

