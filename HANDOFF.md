# Handoff

_Updated: 2026-12-04, after the v0.4.0 release._

## Status

- `main` is at `1f83905`; tag `v0.4.0` is published.
- `NuGet`, `Release`, `CI` and `CodeQL` workflows are green.
- nuget.org accepted `beesum-min` and `beesum-mcp` 0.4.0 (index propagation can
  lag a few minutes). GitHub Packages, the GitHub release and the GHCR images are
  published.
- GHCR now carries both `:latest`/`:v0.4.0` (CLI) and `:mcp`/`:v0.4.0-mcp`
  (MCP server).

## What shipped in v0.4.0

- **MCP Streamable HTTP**: `beesum-mcp --http` serves the same tools at
  `POST /mcp` (protocol 2025-03-26 / 2025-06-18), stateless, loopback-bound by
  default, bearer token for non-loopback binds, Origin/Host checks, 1 MiB body
  cap, 10 min request timeout, 16 concurrent requests.
- `McpServer.HandleMessageAsync` is shared by stdio and HTTP; stdio is unchanged
  and remains the default. `--help` documents the flags.
- Multi-target Dockerfile (`cli` default, `mcp` target); the release workflow
  builds and pushes both.
- Tests: 368 total (Core 254, Mcp 48, Min.Cli 58, Testing 8), build 0 warnings.

## What shipped in v0.3.0

- Multi-platform extraction (any yt-dlp site), SRT-only sites without ffmpeg.
- Colorized Spectre.Console TUI, `--json` `stats`, shared `UrlPolicy`.
- Fixes: stale `.vtt`, process-runner drain race, UTF-8 MCP stdio, Ollama
  `num_ctx`, truncated summaries, TED concatenated WebVTT cues.
- Real measurements: YouTube auto captions 90.1 % saved, YouTube manual 32.5 %,
  TED 46.1 %. Only the two dotnet tools are published.

## Next up

1. **Promotion**: r/mcp and r/LocalLLaMA posts (60–88 % token reduction,
   local-first, stdio + HTTP), PR to awesome-mcp-servers, repo topics.
2. **Client examples**: OpenCode/Claude HTTP config examples in
   `docs/package-readme-mcp.md`; the standard configs use `"type": "http"` or
   `"streamable-http"` depending on the client.
3. **Small items**: `--help` in ru/en; `dotnet test` on .NET 10 SDK; tidy
   `.aider`/`.opencode` artifacts; deploy the MkDocs site from `gh-pages`
   (no workflow currently does it).

## Environment

- Build: `dotnet build beesum-min.slnx -p:NuGetAudit=false -m:1 -nodeReuse:false`
- Tests: `dotnet run --project tests\Beesum.Core.Tests` (same for Mcp, Min.Cli,
  Testing). `dotnet test` may be unavailable; see
  `docs/troubleshooting/vstest-low-integrity.md`.
- yt-dlp is installed user-local under `%APPDATA%\Python\Python315\Scripts`
  (not on the default PATH). ffmpeg is not needed by the app.
- `NO_COLOR=1` is set in the harness environment, so TUI screenshots there are
  monochrome; the demo clears it.
- Pack locally with Git Bash: `"C:\Program Files\Git\bin\bash.exe" -c "bash scripts/pack.sh"`.
- Docker Desktop is available; both Docker targets were built and smoke-tested
  locally, and the release workflow built/pushed them.
- WSL2 is available (`openSUSE-Tumbleweed`); it has no .NET SDK/yt-dlp yet.
