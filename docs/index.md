# beesum-min

Local-first CLI and MCP server for **token-efficient transcript extraction and AI
summarization**: yt-dlp + WebVTT + local or API LLMs. Works with YouTube, Vimeo,
TED, Twitch and any other site yt-dlp supports.

```bash
dotnet tool install -g beesum-min
beesum-min "https://www.youtube.com/watch?v=..." --timestamps
```

`transcript-only` is the default. Ollama stays local; cloud providers are
opt-in. YouTube-style rolling captions shrink by up to ~88 % before a model
sees them; `--json` exposes the measured `stats`.

Real `--json` runs on 2026-12-04: YouTube auto captions (25:41) saved 90.1 % of
characters, a 3blue1brown video (9:51) 32.5 %, a TED talk (18:32) 46.1 %. The
bundled sample shrinks from 4,266 to 529 characters (87.6 %); `--json` reports
the same measurements for your own videos.

## Start

- [Install](install.md)
- [CLI](cli.md)
- [MCP](mcp.md) — stdio or Streamable HTTP
- [Library](embedding.md) — `dotnet add package Beesum.Core`
- [Security](security.md)

The local core is host-agnostic; the MCP server can run over stdio or Streamable
HTTP.
