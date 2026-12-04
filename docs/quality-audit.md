# Code quality audit — beesum-min (Phase 1)

- **Date:** 2026-12-04
- **Revision audited:** `1fd5989` (`docs: update handoff for the embedding PR`), branch `feat/embedding-facade`, PR #36, version `0.5.0`.
- **Mode:** read-only audit. No production code was changed. This branch adds this document and a compact `README.md`.
- **Scope:** build, tests, formatting, package vulnerabilities, coverage, core pipeline/MCP/CLI code, storage and LLM providers, the test suite, CI, and public documentation.

> **The brief is stale.** It describes `0.4.0`, 123 files, ~12,300 lines, and 368 tests. The working tree is `0.5.0` on the embedding-facade branch: **129 `.cs` files, 12,835 non-blank lines, 378 passing tests**. The numbers below are from the actual tree. If the audit is meant to describe `main` at `v0.4.0`, re-run it on that commit; the findings that are not embedding-specific still apply.

## Phase 2 status (2026-12-04)

The P0 and most P1 findings were implemented as a stack of small PRs on top of
`docs/quality-audit` (PR #37):

| PR | Branch | Scope |
|---|---|---|
| [#38](https://github.com/air-catfish/beesum-min/pull/38) | `phase2/storage` | P0-1, P1-9: fail closed on unreadable stores, unique temp files, serialized cache writes, disposables |
| [#39](https://github.com/air-catfish/beesum-min/pull/39) | `phase2/selection` | P1-1, P1-2: per-call staging directories, deterministic fallback, `--sub-langs all` handling, `SummaryResult.Language` + JSON |
| [#40](https://github.com/air-catfish/beesum-min/pull/40) | `phase2/mcp-providers` | P1-3, P1-6, P1-7, P1-8, P1-12, P1-13, P1-14: update wiring, MCP logging/sanitizing, bounded shutdown, retry parity, aliases, Doctor, stderr cleanup |
| [#41](https://github.com/air-catfish/beesum-min/pull/41) | `phase2/ci-tests` | P1-4, P1-5 (partial): format gate, coverage floor, HTTP concurrency/Host/Origin, pagination, cancellation, storage concurrency |
| [#42](https://github.com/air-catfish/beesum-min/pull/42) | `phase2/docs` | P1-11, P2-12: docs accuracy, compact README, CONTRIBUTING, HANDOFF/CHANGELOG |

Verification after the stack: **412 tests green** (Core 284, MCP 59, CLI 59,
Testing 8, Samples 2), **build 0 warnings**, **`dotnet format --verify-no-changes`
passes**, and the new coverage script reports **76.70 % production line
coverage** (floor 70 %). Both gates run in CI.

Still open: **P1-10** (CJK token estimate / surrogate-safe chunk cuts) and
**P1-15** (ProcessRunner buffering and the synchronous drain) were intentionally
deferred; they need behavior changes that deserve their own PRs. P2 cleanup is
mostly deferred, except docs and formatting. The dead API decision (P2-3) is
partial: the update check is wired and tested; `ProbeAsync`, `GetInfoAsync`,
`DisplayName`, cache/history, and the settings/secret write methods still have
no production caller.

## 1. Baseline (reproduced)

Environment: .NET SDK `10.0.403`, runtime `10.0.15`, Windows 11, PowerShell 7. Commands match `HANDOFF.md` unless noted.

| Check | Result | Notes |
|---|---|---|
| Build | **0 warnings, 0 errors, 37 s** | `dotnet build beesum-min.slnx -p:NuGetAudit=false -m:1 -nodeReuse:false` |
| Tests | **378 / 378 passed** (Core 262, MCP 48, CLI 58, Testing 8, Samples 2) | Both `dotnet run --project tests/...` and `dotnet test beesum-min.slnx --no-build` work on this machine. The VSTest workaround is still useful for the environment described in `docs/troubleshooting/vstest-low-integrity.md`. |
| Format | **16 errors on a clean clone**: 10 `WHITESPACE`, 6 `IMPORTS` | `dotnet format beesum-min.slnx --verify-no-changes`. The local working tree reports 57 because 41 files have CRLF line endings locally while the committed blobs are LF; that part is a working-tree artifact, the other 16 are committed. |
| Vulnerable packages | **None** | `dotnet list beesum-min.slnx package --vulnerable --include-transitive`, 10 projects, all clean. |
| Coverage (line / branch) | **75.38 % / 59.90 %** production assemblies | `dotnet-coverage` 18.12.0, one collection per suite, merged. 4,216 / 5,593 lines and 1,195 / 1,995 branches. |
| Size | 129 `.cs` files, 15,021 physical lines, 12,835 non-blank | Excludes `bin`, `obj`, and `.opencode/node_modules`. |
| `dotnet test` availability | Works here | `HANDOFF.md` says it “may be unavailable”; that is environment-specific, not a project fact. |

Coverage by assembly:

| Assembly | Line | Branch | Comment |
|---|---:|---:|---|
| `Beesum.Core` | 84.78 % | 72.10 % | Good for a library of this size. |
| `beesum-mcp` | 75.69 % | 50.95 % | Protocol branches and failure paths are thin. |
| `beesum-min` (CLI) | **48.38 %** | **42.54 %** | `Program`, `Doctor`, `CliSavePrompts`, `McpOptions`, and the TUI run/progress path are largely at 0 %; `Tui.RenderResult` is tested. |
| `Beesum.Testing` | 69.20 % | 54.55 % | Fakes are partly exercised. |
| `01-quick-start` | 83.87 % | 58.33 % | Sample only. |

**Reading of the baseline.** The build and test claims in `HANDOFF.md` are true. The two claims that are not true are “0 warnings” being the whole quality gate (format is broken and ungated) and “378 tests” implying broad behavior coverage (the CLI entry points and HTTP concurrency are not covered). Coverage is respectable for Core, weak for the two binaries that users actually run.

## 2. Verdict

**Good, and worth preserving:**

- The layering is clean: `Models` / `Abstractions` / `Pipeline` / `Llm` / `YtDlp` / `Storage`; implementations are internal, contracts are public. The interface seams are real, not decorative.
- `VttParser` is the strongest piece of code in the repo: generated regex, real-world TED/YouTube cases, deterministic deduplication, and property/unit tests around the hard cases.
- Failures are returned as `SummaryResult.IsSuccess == false` instead of exceptions at the pipeline/provider boundary. That is a deliberate, documented contract and it is followed consistently.
- The security posture is unusually explicit for a small project: `SECURITY.md` names the DNS limitation, the HTTP transport is loopback-first, bearer comparison is constant-time, `Origin` is checked, bodies are capped, and `BEESUM_ALLOW_PRIVATE_URLS` is opt-in.
- The mechanical async/disposal smells people usually fear are absent: no `async void`, no `Task.Run`, no `.Result`, no `.Wait()`, no fire-and-forget outside the HTTP server’s tracked request list, no `catch { }`.
- XML documentation is enforced for public API (`GenerateDocumentationFile` + warnings-as-errors), so the public surface is documented rather than aspirational.

**Weak, and worth fixing before calling it defensible:**

1. **One silent data-loss path** in the file-backed settings/secrets stores.
2. **Subtitle selection is not deterministic and is not concurrency-safe when a persistent directory is configured.**
3. **A public update-check API is permanently `false`** because DI never gives it an `HttpClient`.
4. **The format gate is missing**, and 16 formatting defects are committed.
5. **The tests do not cover the code most likely to break**: CLI entry points, `McpOptions`, HTTP host/origin positive cases, 16-way concurrency, in-flight cancellation, and `get_transcript` pagination.
6. **Documentation drift is material**: the shipped MCP package README contradicts itself about HTTP, the README’s headline numbers are stale, and the language-selection doc promises a JSON field that does not exist.
7. **Dead/speculative API surface** (probe/update/info, cache/history, settings writes) is large enough to mislead embedders about what the library actually does.

Severity rubric used below: **P0** = release blocker with silent data loss/corruption; **P1** = user-visible correctness, security, or reliability defect, or a shipped document that is false; **P2** = maintainability, dead code, polish, and docs drift with no data-loss impact.

## 3. Findings

### 3.1 P0

| ID | Location | Evidence | Why it matters | Fix |
|---|---|---|---|---|
| **P0-1** | `src/Beesum.Core/Storage/FileSettingsStore.cs:101-103`, `:58-60`, `:108-126`; `src/Beesum.Core/Storage/DpapiSecretStore.cs:101-103`, `:52-54` | `catch (IOException) { _cache = new(); }`, `catch (JsonException) { _cache = new(); }` (secrets also catches `CryptographicException`); the next `SetAsync` writes only the in-memory dictionary. | A transient read failure (AV lock, profile change, corrupt JSON) is interpreted as “no settings/secrets”, and the next write **permanently replaces the file with only the new key**. This is silent loss of all API keys/settings, exactly the kind of failure a small local tool cannot afford. | Distinguish “file missing” from “file unreadable/corrupt”. On corruption, move the original to `*.corrupt-<timestamp>` and throw/return an explicit error; never overwrite from an empty cache. Only create an empty dictionary when `File.Exists` is false. Add regression tests that write invalid JSON and a locked file, assert the original bytes still exist and an explicit error is surfaced. |

No P0 security bypass was found in the HTTP transport: token comparison is constant-time, non-loopback binds require a token (`HttpMcpOptions.cs:151-156`), and `Origin` is loopback-only (`HttpMcpServer.cs:212-220`). The known DNS-resolution limitation is documented in `SECURITY.md:66-67`; the test gap is P1-5, not a hidden bypass.

### 3.2 P1

| ID | Location | Evidence | Why it matters | Fix |
|---|---|---|---|---|
| **P1-1** | `src/Beesum.Core/YtDlp/YtDlpService.cs:263-267`, `:315-324`, `:528-555`; `src/Beesum.Core/Pipeline/SummarizerPipeline.cs:641-647` | `startTime = DateTime.UtcNow.AddSeconds(-2)`; `return files.Count > 0 ? files[0] : null;` | With a configured `SubtitlesDirectory`, two concurrent calls share the directory. Selection filters by language only, never by video id, so call A can pick up a file that call B just wrote (or a stale file whose timestamp falls in the tolerance window) and summarize the **wrong video**. The default (per-call temp dir) is safe; the documented embedding path is not. | Give each invocation its own subdirectory under the configured root (and clean it up), or make yt-dlp write an id-scoped name and select only files whose stem matches the requested video id. Add a concurrency test with two simultaneous fake downloads producing `a.ru.vtt` and `b.ru.vtt`. |
| **P1-2** | `src/Beesum.Core/YtDlp/YtDlpService.cs:528-555`; `docs/languages.md:22-24`; `src/Beesum.Core/Models/SummaryResult.cs` | `SelectSubtitleFile` falls back to `files[0]`; `SummaryResult` has no `Language`; JSON output has no language field. | `--sub-langs all` (or any selector that matches nothing) silently returns an arbitrary first file. The docs promise “the JSON/Language field tells you what you got”, but no such field exists. Users cannot tell which language was summarized, and tests lock in the arbitrary fallback (`SubtitleSelectionTests.cs:31-34`). | Make selection deterministic and explicit: for `all`, prefer the site/original language or return an actionable error; for unmatched selectors, include the available languages in a `Language` result field. Add `Language` to `SummaryResult`/JSON (additive in `0.x`) or remove the doc claim. Test `all`, unmatched, and multi-file cases. |
| **P1-3** | `src/Beesum.Core/DependencyInjection/ServiceCollectionExtensions.cs:152-158`; `src/Beesum.Core/YtDlp/YtDlpService.cs:130-183` | DI constructs `new YtDlpService(..., extraArgs:, logger:, subtitleLanguages:)` and never passes `httpClient`; `CheckForUpdatesAsync` starts with `if (_httpClient is null) return false;`. | The only update-check API is dead and always reports “no update”. `Doctor` implements its own HTTP checks instead, so the public member is a trap for embedders. | Wire `IHttpClientFactory` into the registration and test the method, or delete `CheckForUpdatesAsync`/`UpdateAsync` plus `GetInfoAsync` and `VideoInfo` if they are not part of the intended surface. Do not leave a public method that cannot work. |
| **P1-4** | `.github/workflows/ci.yml`; committed files listed below | No `dotnet format` step. On a clean clone: `SummarizerPipelineTests.cs(332,6)` and `(357,6)`, `CliOptionsParserYtDlpArgsTests.cs(181,6)`, `(203,6)`, `(225,6)`, `(230,6)`, `(247,6)`, `(260,6)`, `JsonOutputTests.cs(65,6)`, `(165,11)` report `WHITESPACE`; six files report `IMPORTS`. | The repository cannot pass its own documented style policy. Because the compiler does not enforce `dotnet format`, this will keep regressing. | Fix the 16 errors (mostly `}    [Fact]` on one line and using order), then add `dotnet format beesum-min.slnx --verify-no-changes --no-restore` to the `build-test` job. Keep it after build so analyzers have assets. |
| **P1-5** | Test suite; coverage table | `beesum-min` line coverage 48.38 %; `Program`, `Doctor`, `CliSavePrompts`, `McpOptions`, and the TUI run/progress path are at/near 0 %; no test starts more than one HTTP request; all cancellation tests are pre-cancelled; `get_transcript` success/pagination is never exercised. | The tests are strong on pure logic (parser, chunker, providers) and weak on the integration seams where regressions actually hurt: exit codes, batch output, HTTP limit, host/origin acceptance, in-flight cancellation, pagination boundaries. | Add a focused integration set, not a rewrite: (a) 32 parallel POSTs with one failing handler; (b) cancel after the request has started; (c) fake successful `get_transcript` with `offset`/`limit`/footer/offset-past-end; (d) `Host: attacker` → 403 and loopback `Origin` → 200; (e) CLI `Program` tests for `--stdin`, `--batch`, `--json`, exit codes. |
| **P1-6** | `src/Beesum.Mcp/McpServer.cs:449-451`; `src/Beesum.Mcp/HttpMcpServer.cs:100-112` | `catch (Exception ex) { return new ToolOutcome($"Tool failed: {ex.Message}", IsError: true); }`; HTTP logs only `Console.Error.WriteLine($"beesum-mcp http: {ex.Message}")`. | The stdio server has **no logger at all**, so a failing tool leaves no server-side trace. The model receives raw `ex.Message`, which can contain local paths or provider internals, and the operator cannot diagnose it. | Inject `ILogger<McpServer>`/`ILogger<HttpMcpServer>` (optional, `NullLogger` default), log the exception with context, and return a stable, sanitized message to the client. Keep the correlation between request id and logged error. |
| **P1-7** | `src/Beesum.Mcp/HttpMcpServer.cs:291-297`, `:321-330` | `await response.OutputStream.WriteAsync(bytes)` has no token; `DrainAsync` does `await Task.WhenAll(tasks)` with no timeout. | A dead client can hold one of the 16 slots while the response write blocks. Shutdown awaits every tracked handler with no bound, so a handler stuck in the uncancellable response write can delay it past the 10-minute request timeout (the timeout covers `ReadBodyAsync`/`HandleMessageAsync`, not the write). | Pass a linked token/timeout to response writes (or bound the write with `CancelAfter`), and cap `DrainAsync` with a shutdown timeout; log/abort the remainder. Add a test with a client that stops reading. |
| **P1-8** | `src/Beesum.Core/Llm/HttpRetry.cs`; `AnthropicLlmProvider.cs:133`, `GeminiLlmProvider.cs:136`; `OpenAiCompatibleLlmProvider.cs:160`, `OllamaLlmProvider.cs:141`; `CHANGELOG.md:181` | Only Anthropic and Gemini call `HttpRetry.SendAsync`; OpenAI and Ollama send once. CHANGELOG says “Retries for HTTP 429/5xx with Retry-After”. | OpenAI-compatible endpoints (OpenRouter, Together, LM Studio) and Ollama are exactly where 429/503 happen. The changelog overclaims and behavior is inconsistent across providers. | Apply the same retry policy to all four providers (or document why not), unit-test `HttpRetry` for 429, 5xx, `Retry-After`, exhaustion, and cancellation during delay, and correct the changelog. |
| **P1-9** | `src/Beesum.Core/Storage/FileSettingsStore.cs:12`; `DpapiSecretStore.cs:18`; `JsonSummaryHistory.cs:14`; `FileTranscriptCache.cs:49-57`; `ServiceCollectionExtensions.cs:132-135` | The three stores own `SemaphoreSlim` but do not implement `IDisposable`; `SetAsync` uses a fixed `path + ".tmp"`. | The container cannot dispose the semaphores, and two concurrent `SetAsync` calls for the same cache key can write the same temp file (interleaved/partial JSON or a failed move). The docs advertise concurrent use, and `ITranscriptCache` is public. | Implement `IDisposable` (or `IAsyncDisposable`) and let DI own disposal; use `path + "." + Guid.NewGuid("N") + ".tmp"` and delete on failure. Add concurrent write tests for settings, secrets, and cache. |
| **P1-10** | `src/Beesum.Core/Pipeline/TokenEstimator.cs:12-16`; `TranscriptChunker.cs:65-94` | `(text.Length + 2) / 3`; `text.Substring(start, length)`. | The estimator is tuned for Latin/Cyrillic; CJK is usually closer to 1–2 chars/token, so long Chinese/Japanese transcripts are under-estimated and can overflow the context. `Substring` can split a surrogate pair, producing invalid UTF-16 in a chunk. | Estimate by script class (count CJK code points with a lower chars-per-token ratio) and cut chunk text on `Rune`/`StringInfo` boundaries. Add tests for CJK, emoji, and a single oversized segment. |
| **P1-11** | Docs (see P2-12) | `docs/package-readme-mcp.md:108` “There is no HTTP transport” contradicts lines 45-56 of the same file; README headline numbers are stale; `docs/languages.md:24` promises a `Language` JSON field; README/`SECURITY.md` claim keys come from the “platform secret store” although CLI/MCP only read env. | These are shipped/user-facing contracts. The MCP package README is packed into the NuGet package, so the contradiction ships to users. | Fix the statements or the code (prefer code where the doc describes a useful contract, e.g. `Language`). Do not rewrite the whole docs site in this pass. |
| **P1-12** | `src/Beesum.Mcp/McpOptions.cs:9-12`; `CliConfiguration.cs:47-57` | MCP uses the raw `BEESUM_PROVIDER` value; CLI normalizes `openai`/`claude`/`google`. | `BEESUM_PROVIDER=openai` (a natural spelling, and the one in CLI help) makes the MCP server advertise summarize tools and then fail with “provider not registered”. | Normalize once in a shared helper and use it in both hosts; add a test for `openai`, `claude`, `google`, and `openai-compatible`. |
| **P1-13** | `src/Beesum.Min.Cli/Doctor.cs:34-54`, `:135-143`, `:198-214`, `:243-246` | Resolver failure adds `Fail ex.Message`, then `resolution is null` adds a second `yt-dlp` fail; `catch (Exception)` around update checks swallows `OperationCanceledException`; `ProviderKeyCheck` only reads the default env var and ignores `--api-key-env`. | Doctor prints duplicate/incorrect diagnostics and ignores Ctrl+C during `--check-updates`; it can warn about a missing key that the user supplied through `--api-key-env`. | Add a single failure check, rethrow caller cancellation, and pass the resolved key variable into the provider check. Add tests around `TryVersionAsync` failure and cancellation. |
| **P1-14** | `src/Beesum.Core/YtDlp/YtDlpService.cs:309-312`; `McpServer.cs:449-451`; `ProviderSupport.cs:29-32` | Raw `yt-dlp` stderr is returned as `ErrorMessage`; raw `ex.Message` is returned to the model. | yt-dlp stderr can contain ANSI escapes, local paths, proxy URLs, and internal extractor text. MCP tool results are model-visible and may be logged by the client. | Sanitize (strip ANSI, truncate to ~300 chars, keep the first actionable line) and log the full detail server-side. Keep raw stderr out of protocol output. |
| **P1-15** | `src/Beesum.Core/Processes/ProcessRunner.cs:38-41`, `:56-58` | `StringBuilder` accumulates all stdout/stderr; `process.WaitForExit()` is synchronous after the async wait. | A verbose yt-dlp run (progress bars, retries) can buffer a lot of text; the sync wait blocks a thread for the drain. Not a correctness bug today, but it is the wrong shape for a library that advertises concurrency. | Use bounded capture (or `--quiet --no-progress` for non-info calls), keep the sync drain with a comment/timeout, and test large output. |

### 3.3 P2

| ID | Location | Evidence | Why it matters | Fix |
|---|---|---|---|---|
| **P2-1** | `tests/Beesum.Core.Tests/Pipeline/TokenEstimatorTests.cs:32-34`; `tests/Beesum.Core.Tests/Llm/LlmProviderContractTests.cs:57`; `tests/Beesum.Core.Tests/Parsing/VttParserPropertyTests.cs:30`; `tests/Beesum.Testing.Tests/AddBeesumTestingTests.cs:67` | `Assert.Equal(TokenEstimator.Estimate(transcript.ToPlainText()), TokenEstimator.Estimate(transcript));`; `Assert.True(result.Duration is null || result.Duration >= TimeSpan.Zero);`; `Assert.NotNull(transcript);` | These cannot fail for the reason they claim to test. The estimator test reuses the production expression; the duration assertion is always true; the property test only proves “did not throw” over printable ASCII. | Assert concrete values/invariants: fixed token estimates, `Duration > TimeSpan.Zero` on success, segment ordering/timing/content in the property test, and the sentinel request in the in-memory provider test. |
| **P2-2** | `tests/Beesum.Mcp.Tests/HttpMcpServerTests.cs:161-168`; `tests/Beesum.Core.Tests/Processes/ProcessRunnerTests.cs:36-48` | `TcpListener` start/stop/return port; `ping -n 30` / `sleep 0.5` / `/bin/sh`. | Port TOCTOU can make the HTTP tests flaky under parallel classes; the process tests depend on external tools and timing windows. | Retry `HttpListener.Start` on bind failure with a fresh `FreePort()` (or reserve the port), and use a tiny helper executable or skip with a reason when the tool is absent. |
| **P2-3** | `src/Beesum.Core/Abstractions/IYtDlpService.cs:14-20`; `ILlmProvider.cs:12-15`; `ServiceCollectionExtensions.cs:77`; `ITranscriptCache`/`ISummaryHistory`; `BeesumClient.cs:107` | `GetInfoAsync`, `CheckForUpdatesAsync`, `UpdateAsync`, `ProbeAsync`, `DisplayName`, `Services`, cache/history contracts: no production callers (verified by grep). | ~620 lines of public API imply capabilities the product does not use: `ProbeAsync` is only tested, `CheckForUpdatesAsync` is broken, cache/history are never populated, `AddBeesumCore` is obsolete and unused. Embedders will assume these are wired. | Decide per member: wire it (Doctor → `ProbeAsync`/`CheckForUpdatesAsync`), or mark `[Obsolete]` and remove in the next minor, or document “host-owned” for cache/history. Delete the unused `Microsoft.Extensions.Logging.Abstractions` reference in `Beesum.Testing.csproj:22`. |
| **P2-4** | `src/Beesum.Core/Llm/*` | Four `ProbeAsync` bodies and four `ReadUsage` variants; `TryGetString` is duplicated in `ProviderSupport.cs:45`, `OllamaLlmProvider.cs:217`, `YtDlpService.cs:523`, `McpServer.cs:633`; timestamp parsing is duplicated in `CliOptionsParser.cs:366-384` and `McpServer.cs:610-627`. | Every protocol tweak must be made 2–4 times, and the copies already differ (error text, truncation, negative times). | Extract a small `ProviderHttp` helper (send/probe/usage/error formatting) and a shared `ClipTimeParser` in Core; keep provider-specific JSON in the provider. Behavior-preserving, with tests moved to the shared helper. |
| **P2-5** | `src/Beesum.Core/Pipeline/SummarizerPipeline.cs:39`, `:292`; `McpServer.cs:44`, `:54`, `:531`; `McpOptions.cs:12`; `CliOptionsParser.cs:24` | `"transcript-only"` appears 12 times; `BeesumClient.TranscriptOnlyProviderId` exists but is used once. | A typo in one literal silently changes routing (“provider not registered”). | Use the constant everywhere, including `BeesumClient` and MCP. |
| **P2-6** | `src/Beesum.Core/Storage/StoragePermissions.cs:11-35`; `DpapiSecretStore.cs:12`; `YtDlpService.cs:20` | `if (OperatingSystem.IsWindows()) return;` repeated inside `TrySetFile`/`TrySetDirectory`; “replacing this with libsecret / macOS Keychain is planned for v0.2” at 0.5.0; error tells users to set `'ytdlp.path' in settings` although nothing writes settings. | Stale guidance and duplicated guards make the code look unmaintained even where it is correct. | Remove the inner Windows checks; update/delete the stale comments; either add a `settings set` path or drop the settings hint. |
| **P2-7** | `src/Beesum.Min.Cli/Program.cs:270-273` | `catch (Exception ex) { Console.Error.WriteLine($"Fatal: {ex.Message}"); return 1; }`. | Unexpected bugs are reduced to one line with no stack, no log file, and no `--verbose`, making user reports hard to action. | Print `ex` when `BEESUM_DEBUG=1`, or log to stderr with type/stack; keep the friendly line by default. |
| **P2-8** | `src/Beesum.Core/Llm/ProviderSupport.cs:35-40`; `AnthropicLlmProvider.cs:76-77`; `OllamaLlmProvider.cs:151`; `OpenAiCompatibleLlmProvider.cs:168-172` | “invalid API key” (no period), “API key not configured”, “Probe timed out.”, “Summarize timed out.”, `HTTP {code}: {body}` vs `DescribeHttpError`. | Error text is user-visible in CLI/MCP; mixed casing/punctuation and full-vs-truncated bodies look unpolished and leak more than necessary. | Define one error helper in `ProviderSupport` for status mapping and truncation; use it in all four providers. |
| **P2-9** | `src/Beesum.Core/Formatting/MindMapFormatter.cs`; `src/Beesum.Core/Localization/AppLanguage.cs:16` | `AppLanguage` lives in Core but is consumed only by `HelpText.cs:8`; `Clean` strips `()[]{}"` but leaves Mermaid syntax untouched. | Layering: a CLI concern sits in the embedding library. Model output can still break the generated mindmap. | Move `AppLanguage` to `Beesum.Min.Cli` (or document why it is shared); escape/replace Mermaid-significant characters in `Clean`. |
| **P2-10** | `src/Beesum.Mcp/HttpMcpServer.cs:252-272`; `McpServer.cs:597-627` | `contentType.StartsWith("application/json")` accepts `application/jsonp`; `Accept` ignores `q=0`; `GetInt` silently clamps; `ParseTime` accepts negative seconds. | Lenient parsing hides client mistakes and makes the protocol harder to reason about. | Parse the media type properly (`MediaTypeHeaderValue`), respect `q=0`, return `-32602` for out-of-range ints instead of clamping, and reject negative time components. |
| **P2-11** | `src/Beesum.Core/BeesumClient.cs:21-25`; `docs/embedding.md:325-352` | “Instances are thread-safe. … independent requests can run concurrently.” | True for the default pipeline, but not for `SubtitlesDirectory` (P1-1) or the cache/temp-file path (P1-9). An embedder reading only the summary will hit the exception. | Qualify the claim (“thread-safe with the default per-call temp directory; storage overrides must be concurrency-safe”) and link the concurrency section. |
| **P2-12** | `README.md`; `docs/cli.md:32-51`; `docs/mcp.md:61-95`; `docs/json-output.md:87-88`; `docs/security.md:8-10`; `HANDOFF.md:57` | README is 160 lines at the audited commit with the origin story, two benchmark tables, two GIFs, and three overlapping run sections; CLI flags table omits ~15 flags; MCP env table omits `BEESUM_MAX_TOKENS`, `BEESUM_OLLAMA_NUM_CTX`, `BEESUM_ANTHROPIC_*`, `BEESUM_GEMINI_*`; `--json` does not print progress; docs/security still says MCP is stdio-only; HANDOFF lists Russian `--help` as “next” though it exists. | The docs are good in substance but duplicated, which is why the numbers and flags drifted. This is the main “AI-generated volume” tell: long, plausible prose that is no longer maintained against the code. | Single-source the facts: compact README (this branch), move benchmarks to one page, generate/review the flag/env tables from `HelpText`/`McpOptions`, and add a docs check for the sample numbers. |
| **P2-13** | `src/Beesum.Core/*` (43 doc-commented internal/private declarations) | Internal constructor params and properties carry full `<summary>`/`<param>` docs, e.g. `StoragePaths.cs:8-21`, `YtDlpService.cs:29-38`, `FileSettingsStore` constructor. | The package XML doc file advertises internal implementation details that embedders cannot use, while adding noise to every diff. | Document the public surface only; keep internal comments only where they explain a non-obvious decision (the parser/HTTP comments are good examples). |
| **P2-14** | `src/Beesum.Core/Parsing/VttParser.cs:162-184`; `SummarizerPipeline.cs:206-211` | `TimeSpan.FromHours(h)` can throw `OverflowException` on `999999999:00:00`; the pipeline reads the VTT twice (raw text for stats, then parser reads it again). | Untrusted WebVTT can produce an unhandled overflow (MCP catches it as a generic tool error; a library caller sees the exception). Double I/O doubles memory/time for large files. | Bound/validate parsed timestamps and return a parse error; compute stats from the parser's raw content or read once. |

## 4. Top 10 worst offenders

1. **Silent settings/secrets wipe** — `FileSettingsStore.cs:102-103`: `catch (IOException) { _cache = new(); }`, then `SetAsync` writes the empty cache. This is the only P0 and the first thing to fix.
2. **Arbitrary subtitle fallback** — `YtDlpService.cs:555`: `return files.Count > 0 ? files[0] : null;`. Wrong-language transcripts are returned silently; `--sub-langs all` is the obvious trigger.
3. **Shared-directory cross-talk** — `YtDlpService.cs:263-267`: `startTime = DateTime.UtcNow.AddSeconds(-2)` plus language-only selection. Under the concurrency the embedding guide advertises, one call can summarize another call’s video when `SubtitlesDirectory` is configured.
4. **A public update checker that can never work** — `ServiceCollectionExtensions.cs:152-158` never passes an `HttpClient`; `YtDlpService.cs:132` returns `false`. Dead API, false promise.
5. **MCP failure blindness** — `McpServer.cs:449-451`: `catch (Exception ex) { return new ToolOutcome($"Tool failed: {ex.Message}", IsError: true); }`. No logger in the server, raw exception text to the model.
6. **HTTP liveness** — `HttpMcpServer.cs:291-297`: `await response.OutputStream.WriteAsync(bytes)` with no token, and `DrainAsync` with no timeout. A stalled client can pin a slot for 10 minutes.
7. **Shipped contradiction** — `docs/package-readme-mcp.md:108`: “There is no HTTP transport.” while the same file documents it at lines 45-56 and the package contains `HttpMcpServer`.
8. **A test that tests itself** — `TokenEstimatorTests.cs:32-34`: `Assert.Equal(TokenEstimator.Estimate(transcript.ToPlainText()), TokenEstimator.Estimate(transcript))`. It cannot catch a regression in either method.
9. **The CLI is effectively untested** — coverage 48.38 % line / 42.54 % branch; `Program`, `Doctor`, `CliSavePrompts`, `McpOptions`, and the TUI run/progress path are at 0 % (`Tui.RenderResult` is covered). Option parsing is tested; the paths that produce exit codes 0/1/2/130, batch output, and TUI lifecycle are not.
10. **Provider copy-paste + retry gap** — four ~200-line `ProbeAsync`/`SummarizeAsync` implementations with different retry/error behavior (P1-8). The duplication is why one provider retries and another does not.

Honorable mentions: `FileTranscriptCache.cs:49` fixed `.tmp` name (P1-9), `ProcessRunner` unbounded buffers (P1-15), and `BeesumClient`’s unqualified “thread-safe” claim (P2-11).

## 5. Real bugs / blockers (separate from style)

These are behavioral defects, not refactorings. Each needs a regression test before the fix.

| # | Bug | Reproduction | Expected / actual |
|---|---|---|---|
| B1 | Settings/secrets loss | Write valid settings, then make the file unreadable (lock or invalid JSON), then `SetAsync("new", ...)`. | Expected: old values preserved, explicit error. Actual: in-memory cache becomes empty and the file is replaced with only `"new"`. |
| B2 | Update checker always says “no update” | Resolve `IYtDlpService` from `AddBeesum` and call `CheckForUpdatesAsync`. | Expected: HTTP check. Actual: `_httpClient is null` → `false`. `UpdateAsync` uses the same managed-only guard. |
| B3 | Wrong transcript under concurrency | Two `SummarizerPipeline` instances sharing `SubtitlesDirectory`, both requesting `ru`, different videos, one finishes first. | Expected: each result carries its own video. Actual: `SelectSubtitleFile` can return the other call’s `*.ru.vtt`. |
| B4 | `--sub-langs all` picks arbitrary | Download with `all` on a video with `en` and `ru`; run repeatedly/on another FS. | Expected: deterministic/original language or an error. Actual: first file returned, order not specified. |
| B5 | No language in output | `--json` with `--sub-langs ru,en`. | Expected: `language` field (docs say so). Actual: absent everywhere. |
| B6 | Doctor duplicates the yt-dlp failure | Run `doctor` with a broken resolver. | Expected: one `yt-dlp` check with the reason. Actual: the catch adds a fail, then `resolution is null` adds “not found” too. |
| B7 | Doctor ignores Ctrl+C during `--check-updates` | Cancel while the NuGet/GitHub request is pending. | Expected: `OperationCanceledException`/130. Actual: `catch (Exception)` turns it into a warning check. |
| B8 | `BEESUM_PROVIDER=openai` breaks MCP | Start stdio MCP with that env var. | Expected: tools work (CLI accepts `openai`). Actual: tools listed, calls fail “provider not registered”. |

**Release blocker recommendation:** B1, B3, B4, B5 and the shipped README contradiction (Top 10 #7) should be fixed before the 0.5.0 release. B2/B6/B7/B8 can be fixed in the same pass if they are small.

## 6. Test suite assessment

### What is genuinely good

- `JsonOutputTests` are golden-shape tests: the exact serialized JSON is hardcoded, so field renames/schema drift fail immediately.
- `LlmProviderContractTests` is a real contract suite across all five providers (stable id, null request, probe, metadata).
- The fake `HttpMessageHandler` is the right seam: tests assert method, URL, auth header, and body without the network.
- `VttParserTests` covers the hard cases: YouTube rolling windows, cues without blank separators, tags/entities, and both marker cases.
- `TranscriptChunkerTests` asserts lossless concatenation, not just call counts.
- Test isolation is mostly disciplined: GUID temp directories, injected environment accessor, and an explicit synchronous `IProgress` to avoid `Progress<T>` reordering.

### Weak assertions / tautologies

- `TokenEstimatorTests.cs:32-34` — recomputes the expected value with the same production call.
- `LlmProviderContractTests.cs:57` — `Duration is null || >= 0` is always true.
- `VttParserPropertyTests.cs:30` — `Assert.NotNull` on a non-nullable return; only proves “did not throw” for random printable ASCII.
- `AddBeesumTestingTests.cs:67` — asserts the fake’s canned `"summary"`; verifies DI wiring, not summarization.
- `JsonSummaryHistoryTests.cs:21,37` — “newest first” passes on append+reverse; `CreatedAt` ordering is never tested.
- `YtDlpServiceLanguageTests.cs:110` — valid-language theory only asserts `NotEmpty(runner.Invocations)`, not the `--sub-langs` argument.
- `SummarizerPipelineTests.cs:294` — `Directory.Exists(cacheDir)` on a directory the test just created; cannot fail.
- `DpapiSecretStoreTests.cs:24` — round-trip only; a plaintext store would pass.

### Missing high-value cases

- **Concurrency:** no test has more than one HTTP request in flight; the 16-slot semaphore, release-after-exception, and response isolation are untested.
- **Cancellation:** all cancellation tests pre-cancel; nothing cancels during download, parse, between chunks, or during a provider HTTP call.
- **MCP tool behavior:** `get_transcript` success/pagination/footer/offset-past-end, `start`/`end`, invalid `input_format`/`style`/`format`, provider override.
- **HTTP transport:** `Host` rejection, loopback `Origin` acceptance, 413 body cap, 406 `Accept`, supported older protocol version, 16-way concurrency.
- **Malformed input:** `NOTE`/`STYLE` blocks, cue settings, SRT commas, negative/out-of-order timestamps, literal `-->` in text, BOM, empty VTT.
- **Unicode:** only one Cyrillic echo test; no RTL, CJK, emoji/surrogate boundaries, or chunk splitting.
- **CLI:** `Program` (stdin/batch/JSON/exit codes), `Doctor`, `CliSavePrompts`, `Tui.IsEnabled`, `BEESUM_LANG`.
- **Storage:** concurrent reads/writes and corruption recovery (which would have caught P0-1).

## 7. “AI slop” assessment

The usual tells are mostly **absent**, which is worth saying plainly:

- No `async void`, `Task.Run`, `.Result`, `.Wait()`, `GetAwaiter().GetResult()`, or `catch { }` in `src/` (grep-verified).
- The 39 inline comments are specific and explain non-obvious decisions (“TED concatenates cues without a blank separator”, “Ollama silently drops the start of a prompt…”), not “this ensures…” boilerplate.
- Public API has XML docs because CS1591 is enforced for the two library projects; the build would fail otherwise.
- Error-as-result is consistent at the pipeline boundary; `OperationCanceledException` is deliberately rethrown.

The tells that **are** present:

1. **Four-way provider duplication.** `AnthropicLlmProvider`, `GeminiLlmProvider`, `OpenAiCompatibleLlmProvider`, and `OllamaLlmProvider` repeat the same probe/key/timeout/error skeleton; only Anthropic/Gemini use `HttpRetry`. Quote: `ProviderSupport.DescribeHttpError` exists, but OpenAI uses `$"HTTP {(int)response.StatusCode}: {ProviderSupport.Truncate(err)}"` and Ollama uses `$"HTTP {(int)response.StatusCode}: {err}"` (no truncation).
2. **Dead public API that looks alive.** `ProbeAsync`, `GetInfoAsync`, `CheckForUpdatesAsync`, `UpdateAsync`, `DisplayName`, `BeesumClient.Services`, `ITranscriptCache`, `ISummaryHistory`, and `ISecretStore.SetAsync/RemoveAsync` have zero production callers. `CheckForUpdatesAsync` is additionally broken by DI. This is the “speculative abstraction” smell: a full interface shape was designed for consumers that do not exist.
3. **Stale guidance left in place.** `DpapiSecretStore.cs:12` says libsecret/Keychain is “planned for v0.2” while the version is 0.5.0; `YtDlpService.cs:20` tells users to set `'ytdlp.path' in settings`, but no command writes settings.
4. **Magic literals and naming drift.** `"transcript-only"` appears 12 times while `BeesumClient.TranscriptOnlyProviderId` exists; `CliOptions.MaxTokens` vs `BeesumOptions.MaxOutputTokens`; `ApiUrl/ApiModel/ApiKeyEnv` vs the provider-specific names.
5. **Inconsistent error style.** `"invalid API key"` (lowercase, no period), `"API key not configured"`, `"Probe timed out."`, `"Summarize timed out."`, `"Subtitle download timed out."`, and raw `ex.Message` from OS-locale exceptions all reach users.
6. **Overlong docs on internals.** 43 internal/private declarations carry XML docs (`StoragePaths`, `HttpMcpOptions`, internal constructors). The package XML file then advertises APIs users cannot call.
7. **Documentation volume without a single source of truth.** README duplicates `docs/index.md`, `docs/cli.md`, and release notes; the CLI flags table and MCP env table are partial; the headline benchmark numbers drifted (committed sample is 4,266 chars, README says 4,326; saved is 87.6 %, README says 87.8 %). The sample file is 61 lines / 529 clean chars, so the clean side is right.
8. **A short overclaim.** `BeesumClient.cs:22`: “Instances are thread-safe.” It is true for the default per-call temp directory but not for a configured `SubtitlesDirectory` (P1-1) or concurrent cache writes (P1-9).

## 8. Architectural risks

### 8.1 DI lifetimes vs the 16-request HTTP transport

All Core services are singletons (`ServiceCollectionExtensions.cs:132-244`). The pipeline, parser, ProcessRunner, YtDlpService, providers, and `McpServer` are stateless; the HTTP server limits to 16 concurrent requests. The mutable singletons are the storage layer:

| Component | Mutable state | Concurrent safety |
|---|---|---|
| `FileSettingsStore` / `DpapiSecretStore` | `_cache`, `SemaphoreSlim` | In-process safe; undisposed semaphores; **data-loss recovery bug** (P0-1). |
| `JsonSummaryHistory` | `SemaphoreSlim` | In-process safe; no cross-process lock; unbounded file. |
| `FileTranscriptCache` | none | **Fixed `.tmp` race** on concurrent same-key `SetAsync` (P1-9). |
| `YtDlpService` | `_extraArgs`, `_subtitleLanguages` (read-only) | Safe; **shared output directory** is not (P1-1). |
| `SummarizerPipeline` | none | Safe. |
| `McpServer` | none | Safe; no logger. |

The missing piece is not a lock; it is a **per-invocation ownership boundary** for downloaded files. The default temp directory provides it; a configured persistent directory removes it. Tests should assert the boundary, not just the happy path.

### 8.2 Hand-written MCP versus the official C# SDK

The server is ~1,000 lines of hand-written protocol (`McpServer.cs` 659, `HttpMcpServer.cs` 346): a JSON-RPC switch, hand-built tool schemas, two transports, custom auth/origin checks. This buys:

- **Pros:** no dependency; full control over the small tool surface; no session/SSE complexity; easy to audit; the current code is readable and tests cover the basic status matrix.
- **Cons:** protocol evolution is manual (version list at `McpServer.cs:14-15`; no schema validation; `notifications/` with an id is ignored; `shutdown` is a no-op beyond returning `null`; no conformance suite). Every client compatibility fix is bespoke. The official SDK would provide transports, tool discovery/schema generation, logging, session handling, and a conformance-tested protocol core.

**Recommendation:** keep the hand-written server for 0.x (it is small and works), but document the tradeoff and add one conformance seam: run the official SDK **client** against this server in tests (test-only package), or add a `docs/architecture.md` decision record with the supported protocol versions and the explicit non-goals (no SSE, no sessions, no resources/prompts/sampling). Do not rewrite in this phase.

### 8.3 Embedding story

What works: `BeesumClient.Create` gives a private container; `new BeesumClient(provider)` composes with an existing container; `AddBeesum(Action<BeesumOptions>)` is discoverable; `Beesum.Testing` exists; custom providers are registered through `ILlmProvider`; failures are results, not exceptions; cancellation reaches yt-dlp/HTTP/parser.

What a C# developer will trip over:

- **`IOptions<BeesumOptions>` is exposed but has no production consumer.** `AddOptions<BeesumOptions>().Configure(options.CopyTo)` (`ServiceCollectionExtensions.cs:126`) is tested but never read by Core. Mutating `IOptions.Value` changes nothing. Either make options genuinely reloadable or drop the `Microsoft.Extensions.Options` reference and the claim.
- **Two ways to configure, with different lifetimes.** `BeesumClient.Create` builds and owns a container; the constructor takes ownership of nothing. The docs explain it, but the type does not (`Services` can be disposed by the caller despite “do not dispose”).
- **Provider registration is by interface order.** A custom provider added after `AddBeesum` works only because the factory is resolved lazily; a duplicate id loses silently (`FirstOrDefault` in `SummarizerPipeline.cs:73-75`). Document the rule and add a test for duplicate ids.
- **Storage contracts are host-owned but registered by default.** `ITranscriptCache`/`ISummaryHistory` are created but never used; `ISecretStore` is read only when a key provider is null. This is surprising for an embedder who sees the registration and assumes caching/history work.
- **Concurrency is qualified, not absolute.** Default temp dirs are safe; `SubtitlesDirectory`, cache `SetAsync`, and `FileSettingsStore` need the fixes above.
- **No API reference.** `docs/embedding.md` is a good tutorial, but there is no generated reference for `Transcript`, `SummaryResult`, `UrlPolicy`, the contracts, or the error model. XML docs exist; publish them (DocFX or a docs page) rather than writing more prose.
- **Dependency weight.** `Beesum.Core` references the DI implementation (needed by `BeesumClient.Create`/`ServiceCollection`), `Http`, `Options`, `Logging.Abstractions`, and `ProtectedData`. That is reasonable for a .NET library, but it means “just the parser” still pulls the MS DI stack. Consider a separate `Beesum.Core.Parsing` package only if that becomes a real request.

### 8.4 Language selection and error leakage

- `--sub-langs all` passes `IsValidLanguageSelector` (letters, digits, `.`, `_`, `*`, `-`) and is forwarded to yt-dlp. yt-dlp writes every language, and `SelectSubtitleFile` returns `files[0]`. The docs do not mention `all`; the test suite locks the fallback. This is the highest-UX-risk behavior in the CLI: it is silent and cannot be detected from the JSON.
- `ExtractLanguage` takes the text after the last dot, so `my.video.en.vtt` yields `en`, while `DeriveSourceId` takes the text before the first dot, yielding `my` (wrong id). Video ids with dots (non-YouTube) collide in the cache.
- Error strings are mostly actionable (“yt-dlp not found. Install it in PATH…”), but the raw-stderr path and `Fatal: {ex.Message}` are not. For MCP, errors are model-facing; sanitize and truncate.

## 9. Prioritized cleanup plan (small PRs)

Each PR should keep the build at 0 warnings, add regression tests for every behavior change, and run all five suites. Do not bundle unrelated refactors.

### P0 — do first

**PR-1 `fix/storage-safe-recovery`** (P0-1)
- Change `FileSettingsStore.LoadAsync`/`DpapiSecretStore.LoadAsync` to distinguish missing vs corrupt/unreadable; quarantine corrupt files and throw a typed exception on write attempts.
- Add tests: invalid JSON, locked file, first-run missing file; assert original bytes and explicit errors.
- Acceptance: no path turns a read failure into a destructive write.

### P1 — correctness and gates

**PR-2 `fix/subtitle-selection`** (P1-1, P1-2, B3, B4, B5)
- Per-invocation subdirectory under `SubtitlesDirectory` (or id-scoped filenames) and deterministic `all`/fallback policy.
- Add `Language` to `SummaryResult` and JSON; update `docs/languages.md` and `docs/json-output.md`.
- Tests: two concurrent downloads, `all`, unmatched selector, multi-file order, dot-in-id.
- Acceptance: no silent wrong-language/wrong-video result; language is observable.

**PR-3 `ci/format-gate`** (P1-4)
- Fix the 16 committed formatting errors; add `dotnet format --verify-no-changes --no-restore` to CI.
- Acceptance: a clean Linux checkout passes format; CI fails on new violations.

**PR-4 `test/concurrency-and-cancellation`** (P1-5)
- 32 parallel HTTP POSTs (one handler throws), semaphore release, response isolation.
- In-flight cancellation for yt-dlp/HTTP provider; `get_transcript` pagination/footer/offset-past-end.
- Host/Origin positive/negative matrix; CLI `Program` exit codes and batch/JSON.
- Acceptance: new tests fail on the current P1 bugs (where applicable) and pass after the fixes.

**PR-5 `fix/mcp-observability`** (P1-6, P1-14)
- Add optional `ILogger` to `McpServer`/`HttpMcpServer`; log exceptions with request id/context; return sanitized messages; strip ANSI/truncate yt-dlp stderr.
- Tests: failing tool logs once and returns a stable message.
- Acceptance: no raw `ex.Message`/stderr in protocol output.

**PR-6 `fix/http-liveness`** (P1-7)
- Bound response writes and `DrainAsync` with a shutdown timeout; abort slow clients.
- Test: client that stops reading does not pin a slot past the timeout.
- Acceptance: shutdown completes within the configured bound.

**PR-7 `fix/retry-parity`** (P1-8)
- Apply `HttpRetry` to OpenAI/Ollama (or document exception); unit-test 429/5xx/Retry-After/exhaustion/cancel.
- Update CHANGELOG.
- Acceptance: all four providers have the same retry semantics.

**PR-8 `fix/provider-aliases-and-doctor`** (P1-12, P1-13, B6, B7, B8)
- Shared provider-id normalizer; MCP and CLI use it.
- Doctor: single yt-dlp failure, cancellation rethrow, `--api-key-env` awareness.
- Tests for `openai`/`claude`/`google` on MCP and the doctor cases.
- Acceptance: the spelling in `--help` works in both hosts; doctor does not duplicate or swallow cancellation.

**PR-9 `chore/dead-api-decision`** (P2-3)
- Wire or delete `ProbeAsync`/`GetInfoAsync`/`CheckForUpdatesAsync`/`UpdateAsync`/`DisplayName`/cache/history/`Services`/`AddBeesumCore`; remove `Microsoft.Extensions.Logging.Abstractions` from `Beesum.Testing.csproj`.
- If deletion is breaking, mark `[Obsolete]` with a removal version and document.
- Acceptance: every remaining public member has a production caller or a documented host-owned purpose.

**PR-10 `fix/docs-accuracy`** (P1-11, P2-12)
- Fix `docs/package-readme-mcp.md:108`, README sample numbers (4,266/87.6 %/1,422), `docs/languages.md` language field, CLI flags table, MCP env table, `--json` progress wording, `docs/security.md` stdio-only wording, secret-store wording.
- Acceptance: the docs audit table has no P1 rows left; numbers match the committed fixture.

### P2 — maintainability

**PR-11 `refactor/shared-parsers`** (P2-4)
- One `TryGetString`, one `ReadUsage` shape, one timestamp parser, one style/format parser, shared probe/error helper; move tests to the shared helper.
- Behavior-preserving; run both suites.

**PR-12 `refactor/storage-cleanup`** (P1-9, P2-6)
- `IDisposable` stores, unique temp names, remove duplicate Windows guards, update stale comments.
- Concurrency tests for all three stores.

**PR-13 `fix/unicode-chunking`** (P1-10)
- Script-aware estimator; Rune-safe chunk cuts; tests for CJK/emoji/surrogate.

**PR-14 `docs/compact-readme`** (P2-12)
- This branch already contains a compact README; add `CONTRIBUTING.md` (build/test/PR rules) and decide whether to keep one GIF or link the docs site.
- Acceptance: README ≤ ~90 lines, one source for flags/env, no duplicate benchmark table.

## 10. Compact README

This branch rewrites `README.md` as a docs-only commit. The outline is:

1. Title + one-sentence pitch + CI/NuGet/MIT badges.
2. What it does: 3 bullets (yt-dlp → clean VTT; optional local/cloud summary; CLI + MCP).
3. One corrected sample stat: 4,266 → 529 chars (87.6 %), ~1,422 → 177 tokens; link the details instead of duplicating two tables.
4. Install: `beesum-min`, `beesum-mcp`, `Beesum.Core`; .NET 10; yt-dlp; `doctor`.
5. Quick start: transcript, Ollama summary, `--json` (one block).
6. MCP: stdio JSON config + one HTTP command + link.
7. Embedding: `BeesumClient` snippet + link.
8. Docs/security/license links.

The goal is not to hide information; it is to stop the README from being a second, stale copy of `docs/`. Benchmarks, demos, and the long feature list belong in `docs/` and the release notes.

## 11. Method and limitations

- Build/tests/format/vulnerable/coverage were run on the actual working tree at `1fd5989`; logs and the merged Cobertura file are under `artifacts/beesum-audit/` in the audit session workspace (not committed).
- Coverage was collected with `dotnet-coverage 18.12.0` (installed globally; **no repository dependency was added**) for each test executable, then merged. Test assemblies are excluded from the production totals above.
- Format was checked twice: on the working tree (57 errors, 41 CRLF artifacts) and on a clean clone at the same commit (16 committed errors). The clean-clone number is the CI-relevant one.
- No live yt-dlp/network integration was run; provider behavior was reviewed statically and through the existing fake-handler tests.
- No official MCP SDK conformance run was performed; the recommendation in §8.2 is a proposal, not a verified result.
- The deployed MkDocs site was not checked; `docs/` was reviewed as source.
