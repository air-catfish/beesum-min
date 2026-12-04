# beesum-min

[![CI](https://github.com/air-catfish/beesum-min/actions/workflows/ci.yml/badge.svg)](https://github.com/air-catfish/beesum-min/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/beesum-min.svg)](https://www.nuget.org/packages/beesum-min)
[![License: MIT](https://img.shields.io/badge/license-MIT-d71920.svg)](LICENSE)

Local-first **CLI and MCP server** for token-efficient transcripts. `yt-dlp`
downloads the subtitles, beesum-min strips WebVTT markup and YouTube's
rolling-window duplicates, and you can optionally summarize with Ollama or a
cloud provider. Nothing leaves your machine unless you pick a cloud model.

On the bundled sample: **4,266 → 529 characters (87.6 %)** and
**~1,422 → 177 tokens**.

<p align="center">
  <img src="docs/demos/quick-start.gif" alt="beesum-min quick start" width="720">
</p>

## See it work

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

A real end-to-end run (progress, then the full result):

<p align="center">
  <img src="docs/demos/gemma3.gif" alt="beesum-min summarizing a real video with gemma3:4b" width="720">
</p>

## Install

```bash
dotnet tool install -g beesum-min
dotnet tool install -g beesum-mcp   # optional MCP server
```

Requires the .NET 10 runtime and [yt-dlp](https://github.com/yt-dlp/yt-dlp) in
`PATH`, in `tools/` next to the app, or via `--yt-dlp`. Install yt-dlp:

```bash
winget install yt-dlp.yt-dlp   # Windows
brew install yt-dlp            # macOS
pip install -U yt-dlp          # Linux / cross-platform
```

Run `beesum-min doctor` to check the setup.

## Use it

```bash
beesum-min "URL" --timestamps                       # clean transcript
beesum-min "URL" --json                             # JSON for scripts & agents
beesum-min "URL" --provider ollama --ollama-model gemma3:4b   # local summary
```

Also ships an [MCP server](docs/mcp.md) (`beesum-mcp`) and an
[embedding API](docs/embedding.md) (`Beesum.Core`). More:
[CLI](docs/cli.md) · [JSON output](docs/json-output.md) ·
[Chunking](docs/chunking.md) · [Benchmarks](docs/benchmarks.md) ·
[Security](SECURITY.md) · [Docs site](https://air-catfish.github.io/beesum-min/).

## License

MIT. Uses `yt-dlp`; comply with the terms of the sites you use.
