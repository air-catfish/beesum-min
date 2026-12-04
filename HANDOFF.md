# Handoff

_Updated: 2026-12-04._

- Branch: `feat/v0.3-tui-and-mcp`
- PR: [#28](https://github.com/air-catfish/beesum-min/pull/28) → `main`
- CI (GitHub Actions `ci` + CodeQL): green on `fbdd159`

## Done in this pass

- Merged `origin/main` (PR #24, CodeQL/dependency updates) into the feature branch.
- SRT-only sites (Rutube) now work without ffmpeg: produced `.srt` files are
  converted to WebVTT before parsing, with unit tests for the conversion and for
  stale-file handling.
- Real measurements taken on 2026-12-04 with `--json` and yt-dlp 2026.11.23:

  | Source | Video | Chars | Saved | ~Tokens |
  | --- | --- | ---: | ---: | ---: |
  | YouTube | 3blue1brown, `fNk_zzaMoSs` (9:51) | 15,078 → 10,174 | 32.5 % | 5,026 → 3,392 |
  | Rutube | Клим Жуков (1:32:55) | 172,056 → 74,554 | 56.7 % | 57,352 → 24,852 |
  | VK | VK Звонки (0:20) | 2,229 → 299 | 86.6 % | 743 → 100 |

- README and `docs/index.md` show the measurements.
- TUI GIF recorded in Windows Terminal: `docs/demos/tui.gif`
  (820×509, 6.3 s, 86 KiB) and linked from the README.
- Verification: `dotnet build` 0 warnings; 347 tests green
  (Core 253, Mcp 28, Min.Cli 58, Testing 8).

## Next up

1. **MCP Streamable HTTP**: evaluate the official C# SDK vs a minimal Kestrel
   host; `--http`/`--port`, bearer-token auth, localhost bind by default, reuse
   `UrlPolicy` for SSRF, Docker instructions, tests; keep stdio working.
2. **v0.3.0 release**: bump `Directory.Build.props` and `.mcp/server.json`, add
   `docs/release-notes/v0.3.0.md`, set `CHANGELOG [0.3.0] - <date>`, tag after
   CI, verify the `nuget.yml` tag-validate job.
3. **Promotion**: r/mcp and r/LocalLLaMA posts, PR to awesome-mcp-servers, repo
   topics.
4. **Small items**: OpenCode/Claude config examples in
   `docs/package-readme-mcp.md`; `--help` in ru/en; `dotnet test` on .NET 10 SDK;
   tidy `.aider`/`.opencode` artifacts.

## Environment

- Build: `dotnet build beesum-min.slnx -p:NuGetAudit=false -m:1 -nodeReuse:false`
- Tests: `dotnet run --project tests\Beesum.Core.Tests` (same for Mcp, Min.Cli,
  Testing). `dotnet test` may be unavailable; see
  `docs/troubleshooting/vstest-low-integrity.md`.
- yt-dlp is installed user-local under `%APPDATA%\Python\Python315\Scripts`
  (not on the default PATH). ffmpeg was installed via winget for experiments but
  the app no longer needs it.
- TUI GIF was captured with `ffmpeg -f gdigrab` from a cmd window in Windows
  Terminal; trim/crop with ffmpeg and build a palette for a small file.
