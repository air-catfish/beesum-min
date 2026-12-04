# beesum-min

[![CI](https://github.com/air-catfish/beesum-min/actions/workflows/ci.yml/badge.svg)](https://github.com/air-catfish/beesum-min/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/beesum-min.svg)](https://www.nuget.org/packages/beesum-min)
[![License: MIT](https://img.shields.io/badge/license-MIT-d71920.svg)](LICENSE)

Local-first **CLI and MCP server** for token-efficient transcripts. `yt-dlp`
downloads the subtitles, beesum-min removes WebVTT markup and YouTube's
rolling-window duplicates, and you can optionally summarize the result with
Ollama or a cloud provider. The transcript stays on your machine unless you pick
a cloud model.

<p align="center">
  <img src="docs/demos/quick-start.gif" alt="beesum-min quick start" width="720">
</p>

## See it work

A real run on the first 2½ minutes of 3Blue1Brown's *But what is a neural
network?* — summarized locally with **gemma3:4b** via Ollama:

```bash
beesum-min "https://www.youtube.com/watch?v=aircAruvnKk" \
  --provider ollama --ollama-model gemma3:4b \
  --from 0:00 --to 2:30 --format markdown
```

```text
## Summary of Transcript

This transcript outlines an introductory explanation of neural networks, focusing on their structure. Here’s a breakdown of the key points:

*   **Human Perception:** The initial discussion highlights the remarkable ability of the human brain to recognize patterns (specifically the digit "3") despite variations in image quality and pixel data.
*   **Problem Definition:** The speaker contrasts the ease of visual recognition with the complexity of creating a computer program to achieve the same result using a neural network.
*   **Neural Network Introduction:** The video aims to explain the fundamental structure of a neural network, avoiding buzzwords and presenting it as mathematical concepts.
*   **Handwritten Digit Example:**  The focus will be on building a neural network to recognize handwritten digits, a commonly used and accessible example.
*   **Simplified Approach:** The introduction will utilize a basic, “vanilla” neural network design to avoid overwhelming viewers with advanced concepts.
*   **Future Content:** Subsequent videos will cover the learning process of neural networks. Resources and code for further exploration will be provided.
```

On the bundled sample: **4,266 → 529 characters (87.6 %)** and
**~1,422 → 177 tokens**.

## Install

```bash
dotnet tool install -g beesum-min
dotnet tool install -g beesum-mcp   # optional MCP server
```

Requires the .NET 10 runtime and [yt-dlp](https://github.com/yt-dlp/yt-dlp) in
`PATH`, in `tools/` next to the app, or via `--yt-dlp`.

Install yt-dlp:

```bash
winget install yt-dlp.yt-dlp   # Windows
brew install yt-dlp            # macOS
pip install -U yt-dlp          # Linux / cross-platform
```

Run `beesum-min doctor` to check the setup.

## Quick start

```bash
# Clean transcript, no model call
beesum-min "https://www.youtube.com/watch?v=..." --timestamps

# Local summary
beesum-min "https://www.ted.com/talks/..." --provider ollama --ollama-model qwen3:8b

# JSON for scripts and agents
beesum-min "https://www.youtube.com/watch?v=..." --json
```

`--from/--to`, `--save-vtt`, `--save-transcript`, `--format mindmap`, `--stdin`,
and `--batch` are covered in [docs/cli.md](docs/cli.md) and `beesum-min --help`.

## MCP

```json
{
  "mcpServers": {
    "beesum-min": {
      "command": "beesum-mcp",
      "env": { "BEESUM_PROVIDER": "transcript-only" }
    }
  }
}
```

For clients that cannot spawn a process:

```bash
beesum-mcp --http --port 8080
# non-loopback bind requires a bearer token:
BEESUM_HTTP_TOKEN=... beesum-mcp --http --bind 0.0.0.0 --port 8080
```

Send `POST http://127.0.0.1:8080/mcp` with `Content-Type: application/json`;
`GET`/`DELETE` return `405`. See [docs/mcp.md](docs/mcp.md).

## Embedding

`Beesum.Core` exposes the same pipeline to .NET code (v0.5.0+):

```csharp
using Beesum.Core;

await using var client = BeesumClient.Create(o => o.OllamaBaseUrl = null);
var transcript = await client.GetTranscriptAsync(url, cancellationToken: ct);
if (!transcript.IsSuccess) Console.Error.WriteLine(transcript.ErrorMessage);
else Console.WriteLine(transcript.Content);
```

The DI path, custom providers, and `Beesum.Testing` are in
[docs/embedding.md](docs/embedding.md).

## Demos

| | |
| --- | --- |
| <img src="docs/demos/real-video.gif" alt="Real video" width="420"> | <img src="docs/demos/json.gif" alt="JSON output" width="420"> |
| <img src="docs/demos/chunking.gif" alt="Chunking" width="420"> | <img src="docs/demos/tui.gif" alt="TUI" width="420"> |

More in [`docs/demos/`](docs/demos/): `stdin`, `custom-prompt`, and
`lecture-notes`.

## Docs

[CLI](docs/cli.md) · [MCP](docs/mcp.md) · [Embedding](docs/embedding.md) ·
[JSON output](docs/json-output.md) · [Security](SECURITY.md) ·
[Docs site](https://air-catfish.github.io/beesum-min/)

## Security

MCP tool URLs are validated: only `http(s)`, no embedded credentials, and
loopback/private/link-local/metadata addresses are blocked by default. The HTTP
transport is loopback-only unless you bind it and configure a token; it speaks
plain HTTP, so terminate TLS in a proxy if you expose it. See
[SECURITY.md](SECURITY.md).

## License

MIT. The tool uses `yt-dlp`; you are responsible for complying with the terms of
the sites you use. Report security issues through GitHub advisories.
