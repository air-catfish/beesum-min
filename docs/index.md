# beesum-min

Local-first CLI and MCP server for **token-efficient transcript extraction and AI
summarization**: yt-dlp + WebVTT + local or cloud LLMs. Works with YouTube,
Vimeo, TED, Twitch and any other site yt-dlp supports.

```bash
dotnet tool install -g beesum-min
beesum-min "https://www.youtube.com/watch?v=..." --timestamps
```

`transcript-only` is the default. Ollama stays local; cloud providers are opt-in.
YouTube-style rolling captions shrink substantially before a model sees them;
`--json` exposes the measured `stats` for your own videos.

## What ships in 0.5.0

| Capability | Status |
| --- | --- |
| Any `http(s)` site that yt-dlp supports | Available |
| WebVTT cleanup: markup stripping, entity decoding, rolling-caption deduplication | Available |
| `transcript-only`, Ollama, OpenAI-compatible, Anthropic, and Gemini providers | Available |
| Map-reduce chunking with a configurable token budget | Available |
| `--timestamps`, `--from` / `--to`, saved VTT/transcript | Available |
| JSON and JSONL output; batch and stdin modes | Available |
| MCP over stdio and Streamable HTTP | Available |
| `Beesum.Core` and `Beesum.Testing` NuGet packages | Available |
| Filler-word/filler-phrase stripping | Not implemented |
| Configurable synthetic marker interval | Not implemented; markers are every 15 minutes |
| Video chapter metadata or chapter selection | Not implemented |
| Transcript cache or summary-history integration | Contracts only; not wired into the pipeline |

See [Roadmap & scope](roadmap.md) for the exact boundaries, and
[Chunking & token budget](chunking.md) for the long-transcript path.

## Start

- [Install](install.md) — .NET 10, yt-dlp, Ollama, Docker
- [CLI](cli.md) — every supported flag
- [MCP](mcp.md) — stdio and Streamable HTTP
- [Library](embedding.md) — `dotnet add package Beesum.Core`
- [Chunking & token budget](chunking.md) — how long transcripts are reduced
- [JSON output](json-output.md) — stable shape for scripts and agents
- [Benchmarks](benchmarks.md) — measured cleanup and token savings
- [Security](security.md) — local-first boundaries and known limits

## Measured on real captions

| Source | Characters | Saved | Estimated tokens |
| --- | ---: | ---: | ---: |
| YouTube auto captions (25:41) | 199,338 → 19,645 | 90.1 % | 66,446 → 6,549 |
| YouTube manual (9:51) | 15,078 → 10,174 | 32.5 % | 5,026 → 3,392 |
| TED (18:32) | 29,678 → 15,990 | 46.1 % | 9,893 → 5,330 |
| Bundled auto-caption sample | 4,266 → 529 | 87.6 % | 1,422 → 177 |

The token figures use the same rough estimate as the chunker, not a model
tokenizer. See [Benchmarks](benchmarks.md) for the method.

## Why local-first

* `transcript-only` never sends the transcript to an LLM.
* Ollama talks only to the configured local endpoint.
* Cloud providers are opt-in and receive the transcript by design.
* The CLI, MCP server, and library share one pipeline, so cleanup behavior does
  not change between hosts.
