# CLI

```powershell
# Transcript only (any yt-dlp site: YouTube, Vimeo, TED, Twitch, ...)
beesum-min "https://www.youtube.com/watch?v=..."

# Local Ollama
beesum-min "..." --provider ollama --ollama-model qwen3:1.7b --format markdown

# JSON for scripts (includes the raw-vs-cleaned token savings)
beesum-min "..." --json

# Clip and save
beesum-min "..." --from 00:12:34 --to 00:18:00 --timestamps `
  --save-vtt clip.vtt --save-transcript clip.md -o notes.md

# stdin
Get-Content captions.vtt | beesum-min --stdin --input vtt --timestamps

# Batch
beesum-min --batch urls.txt --jsonl
```

## Interactive UI

On a real terminal the CLI draws a rounded header, a live stage spinner and a
token-savings table (raw `.vtt` versus the cleaned transcript). The summary
itself stays on stdout, so pipes keep working. The UI is disabled when stdout or
stderr is redirected, for `--json`, `--jsonl` and `--batch`, and for `--stdin`; set
`BEESUM_NO_TUI=1` to force it off.

## Flags

| Flag | Meaning |
| --- | --- |
| `--provider` | `transcript-only`, `ollama`, `openai`, `anthropic`, `gemini` |
| `--style` | `historian`, `programmer`, `neutral` |
| `--format` | `markdown`, `plaintext`, `mindmap` |
| `--local-vtt <path>` | Use a local WebVTT file instead of downloading |
| `-o`, `--output <path>` | Write the result to a file |
| `--prompt-file` | full system-prompt override |
| `--instructions` | append to the built-in prompt |
| `--timestamps` | `[hh:mm:ss]` cues and timestamp-aware prompts |
| `--from` / `--to` | clip transcript by time |
| `--save-vtt` | copy the full VTT |
| `--save-transcript` | write the clipped transcript |
| `--json` | one stable object |
| `--jsonl` | one object per batch item |
| `--stdin` | read a transcript from stdin; `--input text\|vtt` sets the format |
| `--batch` | one URL per line |
| `--no-chunk` | disable map-reduce chunking |
| `--chunk-tokens` | approximate input tokens per chunk (default 6000) |
| `--sub-langs` | subtitle languages, e.g. `ru,en` (default `en`) |
| `--proxy` | passed to yt-dlp |
| `--cookies-file`, `--cookies-from-browser` | yt-dlp cookie sources |
| `--js-runtime` | JS runtime for YouTube challenges |
| `--yt-dlp-args` | extra arguments for every yt-dlp call |
| `--yt-dlp` | override the yt-dlp executable |
| `--api-url`, `--api-model`, `--api-key-env` | cloud provider overrides |
| `--max-tokens` | output token limit (default 1024) |
| `--no-save-prompt` | do not ask where to save files |
| `--doctor`, `--check-updates` | run diagnostics / opt-in update check |
| `--version` | print the version |

Progress goes to stderr; stdout is the result (or JSON). The first Ctrl+C cancels the
pipeline and exits with code `130`; a second one terminates immediately.

Exit codes: `0` success, `1` runtime failure, `2` invalid arguments, `130`
cancelled. `--json` still returns `0`/`1` with an `isSuccess` field.

Environment: `BEESUM_LANG=en|ru`, `BEESUM_NO_TUI=1`,
`BEESUM_OLLAMA_NUM_CTX=<n>`, and the provider key variables
(`OPENAI_API_KEY`, `ANTHROPIC_API_KEY`, `GEMINI_API_KEY`/`GOOGLE_API_KEY`).

## Doctor

```powershell
beesum-min doctor
beesum-min doctor --json
beesum-min doctor --check-updates
```

Checks yt-dlp, deno, temp, Ollama, and the selected provider's key. Update checks
are opt-in and never download anything.
