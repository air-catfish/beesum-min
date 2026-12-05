# beesum-min

Local-first CLI and MCP server for transcripts. `yt-dlp` downloads subtitles for
any site it supports, the parser removes WebVTT markup and the duplicate cues
YouTube repeats while a line is being spoken, and the cleaned text goes to a
local model, a cloud model, or straight to your agent.

Current release: 0.5.0.

```bash
dotnet tool install -g beesum-min
beesum-min "https://www.youtube.com/watch?v=..." --timestamps
```

`transcript-only` is the default, so this command needs no model. Add
`--provider ollama --ollama-model gemma3:4b` when you want a summary.

Auto-captions shrink the most because most of the raw file is repetition. A
45-minute lecture measured here went from 398,499 to 35,719 characters. Manual
captions lose markup and timing, so they shrink less. The numbers and the method
are in [Benchmarks](benchmarks.md).

## Start

- [Install](install.md): .NET 10, yt-dlp, Ollama, Docker
- [CLI](cli.md): flags, languages, prompts, stdin
- [MCP](mcp.md): stdio and Streamable HTTP
- [Interop](interop.md): pipes, editors, HTTP from any language
- [Library](embedding.md): `Beesum.Core` for .NET
- [Chunking](chunking.md): how long transcripts are split
- [JSON output](json-output.md): the stable shape for scripts
- [Benchmarks](benchmarks.md): measured cleanup
- [Security](security.md): what leaves the machine
- [Roadmap](roadmap.md): what 0.5.0 does not do

## Why local

`transcript-only` never sends the transcript to a model. Ollama talks to
`localhost`. Cloud providers are opt-in and see the transcript by design.

The CLI, the MCP server, and `Beesum.Core` run the same pipeline, so cleanup
behaves the same in all three.
