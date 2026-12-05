# Changelog

All notable changes are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.5.0] - 2026-12-05

### Added

- **`Beesum.Core` and `Beesum.Testing` are published to NuGet.** Both libraries
  ship with the same version as the tools, and `scripts/pack.sh`, the `NuGet`
  workflow and the `Release` workflow pack and publish all four packages. This
  supersedes the 0.3.0 decision to keep the libraries source-only.
- **`BeesumClient` facade.** `Create(Action<BeesumOptions>)` or
  `new BeesumClient(IServiceProvider)` with `GetTranscriptAsync`,
  `GetTranscriptFromFileAsync`, `SummarizeAsync`, and `SummarizeFileAsync`, each
  taking a `CancellationToken`, plus `SummarizeCommand` overloads for clipping,
  language selection, saved files, and progress. The DI path is unchanged.
- The offline quick-start sample now uses `BeesumClient`, and a new
  `tests/Beesum.Samples.Tests` project runs it in CI on Windows and Linux.
- Facade tests cover transcript-only routing, configured providers, option
  forwarding, expected failures, cancellation, concurrency, and provider
  ownership.
- The embedding guide now covers install, DI, custom providers, error handling,
  cancellation, concurrency (including the MCP HTTP transport's 16-request
  limit), and testing with `Beesum.Testing`.
- **MCP Registry publishing.** The `MCP Registry` workflow publishes
  `io.github.air-catfish/beesum-min` to the official registry from release tags
  using GitHub OIDC (no long-lived token); this also feeds directory listings.
- **`language` on results.** `SummaryResult.Language` and the CLI JSON `language`
  field report the subtitle language that was used, when known.
- **`ProviderIds.Normalize`** maps the `openai`/`claude`/`google` aliases once, so
  the CLI and MCP server agree on provider ids.
- **MCP cookie support.** `beesum-mcp` reads `BEESUM_COOKIES_FILE`,
  `BEESUM_COOKIES_FROM_BROWSER`, and `BEESUM_YTDLP_PATH`, so a YouTube rate
  limit no longer leaves the server with no way out. `BeesumOptions` gains
  `CookiesFile` and `CookiesFromBrowser`; when both are set the file wins and a
  warning goes to stderr. Neither value is ever logged.
- **`beesum-mcp --doctor`** checks yt-dlp discovery, the transcript cache
  directory, and the configured provider, and prints the same summary as
  `beesum-min doctor`.

### Changed

- Packaging policy: the `beesum-min` and `beesum-mcp` tool packages keep their
  contents and behavior; the library packages are added alongside them, not
  bundled into them. `docs/packaging.md` and `docs/versioning.md` describe the
  four-package release.
- `BeesumOptions.SubtitlesDirectory` is a **staging root**: each call gets a
  private subdirectory that is cleaned up, so concurrent calls cannot read each
  other's downloads. Use `--save-vtt`/`SaveVttPath` to keep a file.
- CI now runs `dotnet format --verify-no-changes` and a production line coverage
  floor (`scripts/coverage.sh`, 70 %). The committed formatting defects and the
  stale README/docs claims were fixed.
- Documentation rewritten for length and tone. `languages.md`, `prompts.md`,
  `editors.md`, and `for-agents.md` were folded into `cli.md`, `interop.md`, and
  `mcp.md`. A `Docs` workflow publishes the MkDocs site to `gh-pages` on every
  push to `main` that touches the docs.

### Fixed

- Settings and secret stores no longer treat an unreadable/corrupt file as empty
  and overwrite every key on the next write; they fail explicitly and leave the
  file untouched.
- Concurrent cache/settings/history writes use unique temporary files and a
  per-store lock; the stores are disposable.
- Subtitle selection is deterministic; `--sub-langs all` asks for a specific
  language when several were downloaded instead of silently picking one, and
  dotted video ids keep their full source id.
- The update check receives an `HttpClient` from DI and is covered by a test.
- OpenAI-compatible and Ollama providers retry 429/5xx with `Retry-After`, like
  Anthropic and Gemini.
- MCP tool failures are logged and returned as sanitized text; HTTP response
  writes honor cancellation and shutdown is bounded; yt-dlp stderr is stripped of
  ANSI and truncated.
- `doctor` no longer reports the same yt-dlp failure twice, honors cancellation
  during `--check-updates`, and checks the variable selected by `--api-key-env`.
- yt-dlp HTTP 429 now returns an actionable message naming
  `BEESUM_COOKIES_FROM_BROWSER=firefox`, `BEESUM_COOKIES_FILE`, and
  `BEESUM_PROXY`, and keeps the original stderr in the same message.


## [0.4.0] - 2026-12-04

### Added

- **MCP Streamable HTTP.** `beesum-mcp --http` serves the same tools over
  `POST /mcp` (protocol `2025-03-26`/`2025-06-18`). It binds `127.0.0.1:8080` by
  default, supports `--port`, `--bind` and a bearer token
  (`BEESUM_HTTP_TOKEN` or `--http-token`, required for non-loopback binds), and
  validates `Origin`/`Host` against loopback. The transport is stateless (no
  session id; GET/DELETE return 405); stdio remains the default. The release
  workflow now also publishes an `mcp` Docker tag built from the same Dockerfile.

## [0.3.0] - 2026-12-04

### Added

- **Any yt-dlp site, not just YouTube.** The CLI and `beesum-mcp` accept any
  absolute `http(s)` URL that yt-dlp supports (Vimeo, TED, Twitch, …).
  MCP tool descriptions and instructions were updated accordingly.
- **Interactive TUI on Spectre.Console.** Rounded panels, a color-coded live
  stage spinner and a raw-vs-cleaned token-savings table (colors respect
  `NO_COLOR`). It turns itself off when stdout/stderr is redirected and for
  `--json`, `--jsonl` and `--batch`; `BEESUM_NO_TUI=1` forces it off. The summary
  itself still goes to stdout only.
- **Transcript statistics.** `SummaryResult.Stats` reports raw and cleaned
  characters/lines, the saved percentage and estimated token counts. `--json`
  exposes the same data as a new `stats` object.
- **`Beesum.Core.Net.UrlPolicy`**: shared URL validation for untrusted callers
  (scheme, embedded credentials, loopback/private/link-local/metadata addresses).
- Ctrl+C now cancels the running pipeline and exits with code `130`; the TUI
  spinner is cleaned up first.
- `SummaryResult.Truncated`: providers report when a reply hit its output limit
  (`stop_reason: max_tokens`, `finish_reason: length`, `finishReason: MAX_TOKENS`,
  `done_reason: length`) or when an Ollama prompt filled the context window. The CLI
  prints a warning to stderr (JSON output is unchanged) and MCP appends a note to
  the summary.
- Ollama requests now set `num_ctx` explicitly: `BeesumOptions.OllamaContextTokens`
  (default 8192, never below `ChunkTokens` + 2048) and the `BEESUM_OLLAMA_NUM_CTX`
  environment variable for the CLI and `beesum-mcp`. Without it Ollama could silently
  cut the start of a long transcript.
- `beesum-mcp`: `BEESUM_MAX_TOKENS` sets the output token limit.
- `get_transcript` and `summarize_url` accept `lang` (up to 5 comma-separated codes) to
  override `BEESUM_SUB_LANGS` per call. Library: `SummarizeCommand.SubtitleLanguages`
  and `IYtDlpService.DownloadSubtitlesAsync(url, dir, languages, ct)` (a default
  interface implementation, so existing implementers keep working). Language codes are
  validated before they reach yt-dlp.
- When no subtitles exist for the requested language, the error now lists the manual
  subtitles and original-language automatic captions the video has.

### Fixed

- The process runner now drains redirected stdout/stderr after the child exits, so
  large `--dump-json` output can no longer be truncated by a race with the
  asynchronous readers.
- A persistent subtitle directory can no longer supply a stale `.vtt` file when a
  download fails: only files written by the current run are considered, and
  `--force-overwrites` keeps repeated runs honest.
- Sites that only publish SRT subtitles now work without ffmpeg: the SRT file is
  converted to WebVTT before parsing.
- WebVTT cues concatenated without a blank separator (TED's player) no longer leak
  timing lines into the transcript.
- `beesum-mcp` reads and writes UTF-8 on stdin/stdout explicitly instead of using the
  console code page, which could garble non-ASCII text on Windows.
- `Beesum.Testing` is no longer packed or published (test doubles for this repo only).
- CI tool-install smoke test reads the version from `Directory.Build.props` instead of
  a hard-coded value; the NuGet publish workflow no longer defaults to an old tag.

### Changed

- Only the two dotnet tools are published now: `Beesum.Core` and `Beesum.Testing`
  are built from source and are no longer shipped to NuGet or GitHub Packages.
- MCP: tool URLs are no longer limited to YouTube hosts; the shared URL policy
  rejects non-http(s) schemes and embedded credentials (see Security).
- `--json` output gains an additive `stats` field; existing fields are unchanged.
- The TUI stats table falls back to a single readable line on narrow terminals, and
  the console switches to UTF-8 so box drawing renders on Windows code pages.
- MCP: with the default `transcript-only` provider the server lists only
  `get_transcript`; `summarize_url` and `summarize_transcript` appear only when
  `BEESUM_PROVIDER` selects a real LLM provider. Server instructions now point
  to `get_transcript` first.
- Pipeline: `transcript-only` no longer splits the transcript into chunks and
  "combines" them back.
- Provider HTTP clients no longer use the default 100-second `HttpClient`
  timeout; each provider enforces its own limit. Ollama now allows 10 minutes
  per request instead of 2.
- `global.json` opts in to the Microsoft.Testing.Platform runner so that
  `dotnet test` works on the .NET 10 SDK.
- `beesum-mcp` package: README rewritten around `get_transcript` and now carries
  the `mcp-name` marker the MCP Registry checks; `server.json` documents the
  environment variables; richer description, tags and release-notes link.

### Security

- MCP tool URLs must be `http(s)`; embedded credentials are rejected, and
  loopback, private, link-local and cloud-metadata addresses are blocked by
  default. `BEESUM_ALLOW_PRIVATE_URLS=1` explicitly opts in for local setups.
  Cloud metadata host names (`metadata.goog`, `metadata.google.internal`,
  `instance-data`, ...) are always rejected.

## [0.2.3] - 2026-11-09

### Added

- MCP `get_transcript`: timestamped transcript text with pagination, no nested LLM call.
- MCP tool annotations and `.mcp/server.json` metadata.

### Changed

- yt-dlp URLs are passed after `--`; non-http(s) URLs are rejected.
- Built-in prompts mark the transcript as untrusted data.
- Smoke fixture moved to `samples/demo/smoke.vtt`; README cleanup.
## [0.2.2] - 2026-11-09

### Added

- `beesum-min doctor` with yt-dlp, deno, temp, Ollama, provider-key checks and
  `--json`.
- Opt-in `doctor --check-updates` for the CLI and yt-dlp; it never downloads or
  installs anything.
- MkDocs documentation site with a future server/connectors section.
## [0.2.1] - 2026-11-09

### Changed

- Updated `xunit.v3` to 4.0.3, `Microsoft.Extensions.*` and
  `System.Security.Cryptography.ProtectedData` to 10.0.14.
- Updated the Docker runtime image and GitHub Actions (checkout v7,
  setup-dotnet v6, cache v6, upload-artifact v7, login-action v4, CodeQL v4).
- Linux CI is pinned to `ubuntu-24.04`.
## [0.2.0] - 2026-11-09

### Added

- `Beesum.Core` NuGet package with `AddBeesum(Action<BeesumOptions>)`,
  `IOptions<BeesumOptions>`, optional `ILogger<T>`, and
  `ISummarizerPipelineFactory`.
- `Beesum.Testing` with in-memory doubles and `AddBeesumTesting()`.
- CLI `beesum-min` with `--json`, `--jsonl`, `--stdin`, `--batch`, and
  `--instructions` / `--prompt-file`.
- Providers: `transcript-only`, Ollama, OpenAI-compatible, Anthropic, Gemini.
- API keys from environment variables only; keyless local OpenAI-compatible
  endpoints.
- Retries for HTTP 429/5xx with `Retry-After`, two-minute request timeout.
- `--from` / `--to` clip the transcript by time; `--save-vtt` and
  `--save-transcript` keep the raw subtitles and the clipped text.
- Interactive save prompts (once per file) with `--no-save-prompt` for scripts.
- NuGet publishing uses OIDC Trusted Publishing (`NuGet/login@v1`); no long-lived
  `NUGET_API_KEY`.
- MCP rejects non-YouTube URLs; Docker runs non-root with pinned checksums; Unix
  storage files are private.
- `--timestamps` for `[hh:mm:ss]` transcript output and timestamp-aware prompts.
- `--format mindmap` for a Mermaid mindmap, with a local Markdown-to-Mermaid formatter.
- `beesum-mcp` stdio MCP server with `summarize_url` and `summarize_transcript`.
- `--sub-langs` and `BeesumOptions.SubtitleLanguages`; the default is now plain
  `en`, and multiple downloaded subtitles are picked in preference order.
- Chunked map-reduce summarization for long transcripts (`--chunk-tokens`,
  `--no-chunk`); usage and duration are summed across calls.
- CI on Windows and Linux, NuGet/GHCR release workflow, Docker image.
- Docs: embedding guide, API providers, JSON schema, editor integration.

### Fixed

- `%TEMP%`-unwritable fallback (BEESUM-001).
- A UTF-8 BOM prepended by Windows pipes to `--stdin`.
- yt-dlp discovery no longer shells out to `which`/`where`; minimal Linux images
  often do not have either binary.
- Empty or broken subtitles fail with "No subtitle text found" instead of sending
  an empty transcript to the model.
- A UTF-8 BOM at the start of a batch file no longer corrupts the first URL.

### Changed

- `Beesum.Core` implementations are `internal`; interfaces, models, and DI are
  the public surface.

[Unreleased]: https://github.com/air-catfish/beesum-min/compare/v0.5.0...HEAD
[0.5.0]: https://github.com/air-catfish/beesum-min/releases/tag/v0.5.0
[0.4.0]: https://github.com/air-catfish/beesum-min/releases/tag/v0.4.0
[0.3.0]: https://github.com/air-catfish/beesum-min/releases/tag/v0.3.0
