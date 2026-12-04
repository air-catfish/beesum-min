# Roadmap and scope

This page records features that are often assumed to exist but are **not** part
of the current `0.5.0` release. It exists so a configuration example or a branch
note is not mistaken for a shipped feature.

## Not implemented

| Capability | Status in 0.5.0 |
| --- | --- |
| Filler-word/filler-phrase stripping | Not implemented. The parser removes markup, entities, and rolling-caption duplicates, not "um", "you know", or similar speech fillers. |
| Configurable synthetic timestamp interval | Not implemented. The parser inserts a marker every 15 minutes; `--timestamps` controls cue-level timestamps, not this interval. |
| Video chapters / chapter slicing | Not implemented. There is no chapter metadata in the CLI, MCP tools, or library models. |
| Transcript cache integration | Contracts exist (`ITranscriptCache`, `FileTranscriptCache`), but the pipeline does not read or write them automatically. |
| Summary-history integration | `ISummaryHistory` and `JsonSummaryHistory` exist as host-owned building blocks; the pipeline does not append entries. |
| MCP `search_transcript` or chunk export | Not part of this repository. MCP exposes transcript and summary tools, not a vector store or retrieval index. |

## Implemented in 0.5.0

- Any `http(s)` site supported by yt-dlp.
- WebVTT cleanup, including rolling-caption deduplication.
- `transcript-only`, Ollama, OpenAI-compatible, Anthropic, and Gemini providers.
- Map-reduce chunking with `--chunk-tokens` and `--no-chunk`.
- `--timestamps`, `--from` / `--to`, saved VTT/transcript files.
- JSON, JSONL, stdin, and batch modes.
- MCP over stdio and Streamable HTTP.
- `Beesum.Core` and `Beesum.Testing` packages.

## Where the work is tracked

- Cache and history: [Good first issues](good-first-issues.md).
- Chunking details: [Chunking & token budget](chunking.md).
- Release history: [Release notes](release-notes/index.md).

If a guide describes a flag or MCP tool that is not on this site, treat it as
unreleased until it appears in the CLI help and a tagged release.
