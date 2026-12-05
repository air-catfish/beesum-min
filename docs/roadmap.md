# Roadmap

What 0.5.0 does not do, so a stray config example is not mistaken for a shipped
feature.

- Filler words (`um`, `you know`) are not removed. The parser removes markup,
  entities, and rolling-caption duplicates only.
- The synthetic marker interval is fixed at 15 minutes.
- No video chapters and no chapter-based slicing.
- `ISummaryHistory` exists as a contract, but the pipeline does not write it.
- No `search_transcript`, no chunk export, no vector store.

The `extended` branch wires the transcript cache, adds a summary cache, a
pluggable token counter, and a whisper fallback; those are opt-in experiments,
not shipped in a release.

## In 0.5.0

Any `http(s)` site yt-dlp supports, WebVTT cleanup with rolling-caption
deduplication, `transcript-only` plus Ollama and three cloud providers, chunking
with `--chunk-tokens` and `--no-chunk`, `--timestamps` and clipping, saved VTT
and transcript files, JSON and JSONL, stdin and batch modes, MCP over stdio and
Streamable HTTP, and the `Beesum.Core` and `Beesum.Testing` packages.

## Where work is tracked

- Cache and history: [good first issues](good-first-issues.md).
- Chunking: [Chunking](chunking.md).
- Releases: [release notes](release-notes/index.md).

If a page on this site describes a flag that is not in `beesum-min --help`, the
page is ahead of the release.
