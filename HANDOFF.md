# Handoff

_Updated: 2026-12-04._

## Status

- `main` is at `41fd1ac`; tag `v0.3.0` is published (NuGet, GitHub Packages,
  GHCR, GitHub release) and the release workflows are green.
- Branch `feat/mcp-http` adds the MCP Streamable HTTP transport and prepares
  **v0.4.0** (version bump, release notes). Merge it, tag `v0.4.0`, and the
  release workflow publishes the new `mcp` Docker image.

## What shipped in v0.3.0

- Multi-platform extraction (any yt-dlp site), SRT-only sites without ffmpeg.
- Colorized Spectre.Console TUI, `--json` `stats`, shared `UrlPolicy`.
- Fixes: stale `.vtt`, process-runner drain race, UTF-8 MCP stdio, Ollama
  `num_ctx`, truncated summaries, TED concatenated WebVTT cues.
- Real measurements: YouTube auto captions 90.1 % saved, YouTube manual 32.5 %,
  TED 46.1 %.
- Only the two dotnet tools are published; `Beesum.Core`/`Beesum.Testing` are
  source-only.

## In progress: MCP Streamable HTTP

- Hand-written transport on `HttpListener` (no ASP.NET Core runtime dependency, so
  a plain `dotnet tool` install works). `McpServer` gained
  `HandleMessageAsync`, reused by stdio and HTTP.
- `beesum-mcp --http [--port 8080] [--bind 127.0.0.1] [--http-token ...]`;
  token can come from `BEESUM_HTTP_TOKEN` and is mandatory for non-loopback binds.
- Loopback bind by default; `Origin`/`Host` must be loopback; bearer compared in
  constant time; 1 MiB body cap; 10 min request timeout; 16 concurrent requests;
  batch arrays rejected with 400; GET/DELETE 405 (stateless, no session id).
- stdio is unchanged and remains the default. `--help` documents the flags.
- Dockerfile is now multi-target: `--target cli` (default, unchanged behaviour)
  and `--target mcp` (`/opt/beesum-mcp/beesum-mcp`). The release workflow builds
  both and publishes `:latest`/`:vX.Y.Z` plus `:mcp`/`:vX.Y.Z-mcp`. Both targets
  were built and smoke-tested locally with Docker.
- Tests: 368 total (Core 254, Mcp 48, Min.Cli 58, Testing 8), build 0 warnings.
  HTTP integration tests cover initialize, tools/list, notifications, auth, 405,
  origin, path, protocol version, content type, batch and 415.

## Next up

1. Merge `feat/mcp-http`, then prepare **v0.4.0** (version bump, release notes,
   tag; the release workflow will publish the `mcp` image).
2. **Promotion**: r/mcp and r/LocalLLaMA posts, PR to awesome-mcp-servers, repo
   topics.
3. **Small items**: OpenCode/Claude config examples in
   `docs/package-readme-mcp.md`; `--help` in ru/en; `dotnet test` on .NET 10 SDK;
   tidy `.aider`/`.opencode` artifacts; deploy the MkDocs site from `gh-pages`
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
- Docker Desktop is available; `docker build --target mcp .` and
  `docker build .` (CLI) were verified locally.
- WSL2 is available (`openSUSE-Tumbleweed`); it has no .NET SDK/yt-dlp yet.
