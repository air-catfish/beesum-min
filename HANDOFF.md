# Handoff

_Updated: 2026-12-04, embedding facade and published library packages._

## Status

- `main` is at `4160b0b`; tag `v0.4.0` is the latest release.
- PR #36 (`feat/embedding-facade`) is open against `main`:
  <https://github.com/air-catfish/beesum-min/pull/36>. Nothing is merged or
  released from it yet.
- The branch bumps the shared version to `0.5.0`, so the next tag (after merge)
  releases the tools and the two libraries together.
- Local verification: `dotnet build` 0 warnings, 378 tests green (Core 262,
  CLI 58, Testing 8, MCP 48, Samples 2), and the offline sample runs with no
  keys.

## What is on PR #36

- **Packaging policy changed back to publishing the libraries.** `Beesum.Core`
  and `Beesum.Testing` are produced by `scripts/pack.sh`, verified by `CI` and
  `NuGet`, and pushed by the existing `NuGet`/`Release` loops. The
  `beesum-min` and `beesum-mcp` tool packages keep their contents and behavior.
  This supersedes the 0.3.0 "only the tools are published" decision.
- **`BeesumClient` facade** in `src/Beesum.Core/BeesumClient.cs`:
  `Create(Action<BeesumOptions>)` or `new BeesumClient(IServiceProvider)`;
  `GetTranscriptAsync`/`GetTranscriptFromFileAsync` (always transcript-only),
  `SummarizeAsync`/`SummarizeFileAsync` (configured provider), plus
  `SummarizeCommand` overloads, progress, and `CancellationToken`.
- **Offline sample** `samples/01-quick-start` now goes through the facade and is
  covered by `tests/Beesum.Samples.Tests`, which CI runs on Windows and Linux.
- **Docs**: `docs/embedding.md` covers package install/source references, the
  facade and DI paths, custom `ILlmProvider`s, expected failures, cancellation,
  concurrency (MCP HTTP accepts 16 concurrent requests; the library imposes no
  cap), and testing with `Beesum.Testing`.
- **Release artifacts**: version `0.5.0` in `Directory.Build.props` and
  `src/Beesum.Mcp/.mcp/server.json`, a `docs/release-notes/v0.5.0.md` draft, and
  `CHANGELOG.md` `[Unreleased]` entries.

## Packaging policy

Four packages share one version: `beesum-min` (tool), `beesum-mcp` (tool),
`Beesum.Core` (embedding library), `Beesum.Testing` (test-only library). The
tools stay user-facing products; the libraries are the supported embedding
surface. `Beesum.Testing` must not appear in production dependency graphs.

## Next up

1. **Merge PR #36 and release `v0.5.0`.** Follow `docs/packaging.md`: move
   `[Unreleased]` to `[0.5.0]`, tag, and let `NuGet`/`Release` publish the four
   packages. Verify `dotnet add package Beesum.Core --version 0.5.0` after index
   propagation.
2. **Promotion**: r/mcp and r/LocalLLaMA posts (60–88 % token reduction,
   local-first, stdio + HTTP), PR to awesome-mcp-servers, repo topics.
3. **Client examples**: OpenCode/Claude HTTP config examples in
   `docs/package-readme-mcp.md`; the standard configs use `"type": "http"` or
   `"streamable-http"` depending on the client.
4. **Small items**: `--help` in ru/en; `dotnet test` on .NET 10 SDK; tidy
   `.aider`/`.opencode` artifacts; deploy the MkDocs site from `gh-pages`
   (no workflow currently does it).

## Environment

- Build: `dotnet build beesum-min.slnx -p:NuGetAudit=false -m:1 -nodeReuse:false`
- Tests: `dotnet run --project tests\Beesum.Core.Tests` (same for Mcp, Min.Cli,
  Testing, Samples). `dotnet test` may be unavailable; see
  `docs/troubleshooting/vstest-low-integrity.md`.
- yt-dlp is installed user-local under `%APPDATA%\Python\Python315\Scripts`
  (not on the default PATH). ffmpeg is not needed by the app.
- `NO_COLOR=1` is set in the harness environment, so TUI screenshots there are
  monochrome; the demo clears it.
- Pack locally with Git Bash: `"C:\Program Files\Git\bin\bash.exe" -c "bash scripts/pack.sh"`.
- Docker Desktop is available; both Docker targets were built and smoke-tested
  locally, and the release workflow built/pushed them.
- WSL2 is available (`openSUSE-Tumbleweed`); it has no .NET SDK/yt-dlp yet.
