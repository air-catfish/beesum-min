# beesum-min

Local-first CLI and MCP server for **token-efficient transcript extraction and AI
summarization**: yt-dlp + WebVTT + local or API LLMs. Works with YouTube, VK,
Rutube, Twitch, Vimeo and any other site yt-dlp supports.

```bash
dotnet tool install -g beesum-min
beesum-min "https://www.youtube.com/watch?v=..." --timestamps
```

`transcript-only` is the default. Ollama stays local; cloud providers are
opt-in. YouTube-style rolling captions shrink by up to ~88 % before a model
sees them; `--json` exposes the measured `stats`.

## Start

- [Install](install.md)
- [CLI](cli.md)
- [MCP](mcp.md)
- [Library](embedding.md)
- [Security](security.md)

The local core is host-agnostic; a server layer is not part of this repository.
