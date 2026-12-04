# Handoff

_Updated: 2026-12-04, after the v0.3.0 release._

## Status

- `main` is at `f7b22b5` (squashed PR [#28](https://github.com/air-catfish/beesum-min/pull/28)).
- Tag `v0.3.0` is pushed; the `NuGet`, `Release`, `CI` and `CodeQL` workflows are green.
- GitHub release `v0.3.0` is published with the two tool packages and `SHA256SUMS`.
- nuget.org received `beesum-min` and `beesum-mcp` 0.3.0 (index propagation can lag
  a few minutes); GitHub Packages and the GHCR Docker image were pushed too.

## What shipped

- Multi-platform extraction (any yt-dlp site) for the CLI and MCP, plus SRT-only
  sites working without ffmpeg (SRT is converted to WebVTT).
- Colorized Spectre.Console TUI with a stage spinner and token-savings table
  (respects `NO_COLOR`); `--json` gains an additive `stats` object.
- Shared `UrlPolicy` (http(s) only, no embedded credentials, private/metadata
  hosts blocked unless `BEESUM_ALLOW_PRIVATE_URLS=1`).
- Fixes: stale `.vtt` reuse, stdout/stderr drain race, UTF-8 MCP stdio, Ollama
  `num_ctx`, truncated summaries, TED-style concatenated WebVTT cues.
- Real measurements on 2026-12-04 (yt-dlp 2026.11.23): YouTube auto captions
  90.1 % saved (199,338 → 19,645 chars), YouTube manual 32.5 %, TED 46.1 %.
- **Packages:** only the `beesum-min` and `beesum-mcp` dotnet tools are published
  now. `Beesum.Core` and `Beesum.Testing` are source-only; `scripts/pack.sh` no
  longer packs them.

## Next up

1. **MCP Streamable HTTP** (v0.4): evaluate the official C# SDK vs a minimal
   Kestrel/`HttpListener` host; `--http`/`--port`, bearer-token auth, localhost
   bind by default, reuse `UrlPolicy` for SSRF, Docker instructions, tests; keep
   stdio working.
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
- WSL2 is available (`openSUSE-Tumbleweed`); it has no .NET SDK/yt-dlp yet.
