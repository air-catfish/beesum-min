# Handoff

_Updated: 2026-12-04, Phase 1 audit and Phase 2 P0/P1 fixes._

## Status

- `main` is at `4160b0b`; tag `v0.4.0` is the latest release.
- PR #36 (`feat/embedding-facade`) is open against `main`:
  <https://github.com/air-catfish/beesum-min/pull/36>. Nothing is merged or
  released from it yet.
- The branch bumps the shared version to `0.5.0`, so the next tag (after merge)
  releases the tools and the two libraries together.
- Local verification: `dotnet build` 0 warnings, **412 tests green** (Core 284,
  MCP 59, CLI 59, Testing 8, Samples 2), `dotnet format --verify-no-changes`
  passes, and production line coverage is **76.70 %** (floor 70 %).
- The Phase 1 audit is in `docs/quality-audit.md`. The Phase 2 fixes are stacked
  on `docs/quality-audit` (PR #37): PR #38 (storage), #39 (subtitle selection),
  #40 (MCP/providers), #41 (CI/tests), #42 (docs). Merge in that order.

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

1. **Merge the stack in order: #37 → #38 → #39 → #40 → #41 → #42.** Each PR is
   based on the previous branch; retarget the next one if GitHub does not do it
   automatically after a merge.
2. **Merge PR #36 and release `v0.5.0`.** Follow `docs/packaging.md`: move
   `[Unreleased]` to `[0.5.0]`, tag, and let `NuGet`/`Release` publish the four
   packages. Verify `dotnet add package Beesum.Core --version 0.5.0` after index
   propagation.
3. **Promotion**: r/mcp and r/LocalLLaMA posts (token reduction, local-first,
   stdio + HTTP), PR to awesome-mcp-servers, repo topics.
4. **Small items**: client examples in `docs/package-readme-mcp.md`; tidy
   `.aider`/`.opencode` artifacts; deploy the MkDocs site from `gh-pages`
   (no workflow currently does it). Remaining audit follow-ups are listed in
   `docs/quality-audit.md` (P1-10, P1-15, and the P2 backlog).


## Environment

- Build: `dotnet build beesum-min.slnx -p:NuGetAudit=false -m:1 -nodeReuse:false`
- Tests: `dotnet run --project tests\Beesum.Core.Tests` (same for Mcp, Min.Cli,
  Testing, Samples). `dotnet test beesum-min.slnx` also works here; the fallback
  in `docs/troubleshooting/vstest-low-integrity.md` is for a specific Windows
  environment issue.
- Format: `dotnet format beesum-min.slnx --verify-no-changes --no-restore`.
- Coverage: `bash scripts/coverage.sh` (requires `dotnet-coverage` + `python3`).
- yt-dlp is installed user-local under `%APPDATA%\Python\Python315\Scripts`
  (not on the default PATH). ffmpeg is not needed by the app.
- `NO_COLOR=1` is set in the harness environment, so TUI screenshots there are
  monochrome; the demo clears it.
- Pack locally with Git Bash: `"C:\Program Files\Git\bin\bash.exe" -c "bash scripts/pack.sh"`.
- Docker Desktop is available; both Docker targets were built and smoke-tested
  locally, and the release workflow built/pushed them.
- WSL2 is available (`openSUSE-Tumbleweed`); it has no .NET SDK/yt-dlp yet.
