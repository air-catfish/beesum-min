# extended

The `extended` branch is a set of three opt-in experiments layered on the stable
`main` line. `main` is the supported surface; nothing on this branch is a release,
and it may change without notice.

## New flags

| Flag | Default | Meaning |
| --- | --- | --- |
| `--token-counter <id>` | `auto` | `heuristic`, `calibrated`, `ollama`, or `auto` |
| `--no-cache` | off | Disable the transcript and summary caches |
| `--refresh` | off | Ignore cached results (still write them back) |
| `--whisper <path>` | unset | Whisper CLI used when a video has no subtitles |
| `--whisper-model <name>` | unset | Model name or `.pt` path for `--model` |
| `--whisper-lang <code>` | unset | Language hint; whisper auto-detects when unset |
| `--whisper-args "<args>"` | unset | Extra args for every whisper call |

With no new flags the output is byte-identical to `main`. `--json` only adds
fields: `cacheHits`, `cacheSource`, and `stats.source`, `stats.counterId`,
`stats.promptTokensActual`.

## Token counters

- `heuristic` — `(characters + 2) / 3`, the exact `main` behaviour.
- `calibrated` — starts at the heuristic, then corrects the ratio from the
  provider's reported `prompt_tokens` after the first call of the run. If the
  correction exceeds 15%, the remaining transcript is re-chunked.
- `ollama` — counts with Ollama's `/api/tokenize`; the endpoint is probed once and
  the answer is remembered. Falls back to the heuristic when unreachable.
- `auto` — Ollama's tokenizer if reachable, otherwise calibrated.

## Caches

Cache directories live under the storage root (default `%APPDATA%/Beesum` on
Windows, `~/.config/Beesum` on Linux/macOS):

- `transcripts/` — parsed transcripts, keyed by source id, language, and the VTT
  parser version.
- `summaries/` — finished summaries, keyed by a SHA-256 over the transcript text,
  system prompt, style, format, provider, model, chunk settings, and counter id.

`beesum-min doctor` reports the cache location and total size.

## Whisper fallback

`--whisper` points at a whisper executable. When yt-dlp finds no subtitles, the
pipeline downloads the best audio track and converts it to WAV with yt-dlp, which
requires **ffmpeg**; without ffmpeg the run fails with a message naming it. The
audio is then transcribed and the result continues through the normal parse,
chunk, and summarize steps. `beesum-min doctor` checks the whisper binary and
ffmpeg when `--whisper` is configured.

## Nightly feed

Nightlies are published to GitHub Packages only (never nuget.org), with no tags or
GitHub releases. The `Nightly` workflow runs at 03:00 UTC and on
`workflow_dispatch`, guarded to the `extended` branch.

Add the feed once (a PAT with `read:packages` scope):

```powershell
dotnet nuget add source "https://nuget.pkg.github.com/air-catfish/index.json" `
  --name github --username air-catfish --password "<PAT>"
```

Install the latest nightly:

```powershell
dotnet tool install -g beesum-min --add-source github --prerelease
dotnet tool install -g beesum-mcp --add-source github --prerelease
```

The nightly version is `0.6.0-nightly.<YYYYMMDD>` passed as a `VersionSuffix`;
`Directory.Build.props` stays at `0.5.0` so `main` is unaffected.
