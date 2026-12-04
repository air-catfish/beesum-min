# Handoff

_Updated: 2026-12-04._

- Branch: `feat/v0.3-tui-and-mcp`
- PR: [#28](https://github.com/air-catfish/beesum-min/pull/28) → `main`
- CI (GitHub Actions `ci` + CodeQL): green on the latest push

## Done in this pass

- Merged `origin/main` (PR #24, CodeQL/dependency updates) into the feature branch.
- SRT-only sites now work without ffmpeg: produced `.srt` files are converted to
  WebVTT before parsing, with unit tests for conversion and stale-file handling.
- WebVTT cues concatenated without a blank separator (TED's player) no longer leak
  timing lines into the transcript (regression test added).
- Real measurements taken on 2026-12-04 with `--json` and yt-dlp 2026.11.23:

  | Source | Video | Chars | Saved | ~Tokens |
  | --- | --- | ---: | ---: | ---: |
  | YouTube, auto captions | `0e3GPea1Tyg` (25:41) | 199,338 → 19,645 | 90.1 % | 66,446 → 6,549 |
  | YouTube, manual | `fNk_zzaMoSs` (9:51) | 15,078 → 10,174 | 32.5 % | 5,026 → 3,392 |
  | TED | The danger of a single story (18:32) | 29,678 → 15,990 | 46.1 % | 9,893 → 5,330 |

- README and `docs/index.md` show the measurements; Russian services were removed
  from user-facing docs, help text, package descriptions and MCP tool descriptions.
- TUI now uses color-coded stages, panels and table rows (cyan rule, green Ready
  panel, magenta table title, red raw / green cleaned rows). `NO_COLOR` disables
  the colors, as usual.
- New TUI GIF recorded in Windows Terminal: `docs/demos/tui.gif`
  (820×509, 6 s, ~53 KiB) and linked from the README.
- Verification: `dotnet build` 0 warnings; 348 tests green
  (Core 254, Mcp 28, Min.Cli 58, Testing 8).

## Next up

1. **MCP Streamable HTTP**: evaluate the official C# SDK vs a minimal Kestrel or
   `HttpListener` host; `--http`/`--port`, bearer-token auth, localhost bind by
   default, reuse `UrlPolicy` for SSRF, Docker instructions, tests; keep stdio
   working.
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
  the app does not need it; TED and SRT-only sites work without it.
- `NO_COLOR=1` is set in the harness environment, so TUI screenshots there are
  monochrome; the demo clears it to show colors.
- The TUI GIF is a real `ffmpeg -f gdigrab` screen recording (not a generated
  cast): a cmd window in Windows Terminal, moved to 40,40 1400×900, cropped to
  1372×852 at (10,32) and rendered with a palette.
- WSL2 is available (`openSUSE-Tumbleweed`); it has no .NET SDK/yt-dlp yet.
