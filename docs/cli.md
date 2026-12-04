# CLI

```powershell
# Transcript only (any yt-dlp site: YouTube, Vimeo, TED, Twitch, ...)
beesum-min "https://www.youtube.com/watch?v=..."

# Local Ollama
beesum-min "..." --provider ollama --ollama-model qwen3:1.7b --format markdown

# JSON for scripts (includes raw-vs-cleaned token savings)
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
| `--prompt-file` | Full system-prompt override |
| `--instructions` | Append to the built-in prompt |
| `--timestamps` | `[hh:mm:ss]` cue times in output and prompt-aware summaries |
| `--from` / `--to` | Clip the transcript by time (`ss`, `mm:ss`, `hh:mm:ss`) |
| `--save-vtt` | Copy the full VTT |
| `--save-transcript` | Write the clipped transcript or summary |
| `--no-save-prompt` | Do not ask where to save files |
| `--json` | One stable JSON object |
| `--jsonl` | One JSON object per batch item |
| `--stdin` | Read a transcript from stdin; `--input text\|vtt` sets the format |
| `--batch` | One URL per line |
| `--no-chunk` | Disable map-reduce chunking |
| `--chunk-tokens` | Approximate input tokens per chunk (default 6000) |
| `--sub-langs` | Subtitle languages, e.g. `ru,en` (default `en`) |
| `--proxy` | Passed to yt-dlp |
| `--cookies-file`, `--cookies-from-browser` | yt-dlp cookie sources |
| `--js-runtime` | JS runtime for YouTube challenges |
| `--yt-dlp-args` | Extra arguments for every yt-dlp call |
| `--yt-dlp` | Override the yt-dlp executable |
| `--api-url`, `--api-model`, `--api-key-env` | Cloud provider overrides |
| `--max-tokens` | Output token limit (default 1024) |
| `--doctor` | Check yt-dlp, deno, temp, Ollama, and the selected API key |
| `--check-updates` | Opt-in update check for the CLI and yt-dlp |
| `--version` | Print version |
| `-h`, `--help` | Show help |

Progress goes to stderr; stdout is the result (or JSON). The first Ctrl+C cancels the
pipeline and exits with code `130`; a second one terminates immediately.

Exit codes: `0` success, `1` runtime failure, `2` invalid arguments, `130`
cancelled. `--json` still returns `0`/`1` with an `isSuccess` field.

## Environment

| Variable | Meaning |
| --- | --- |
| `BEESUM_LANG=en\|ru` | UI language. |
| `BEESUM_NO_TUI=1` | Disable the interactive terminal UI. |
| `BEESUM_OLLAMA_NUM_CTX=<n>` | Ollama context window (default 8192). |
| `BEESUM_ALLOW_PRIVATE_URLS=1` | Allow private/loopback URLs (blocked by default). |
| `OPENAI_API_KEY` | OpenAI-compatible key. |
| `ANTHROPIC_API_KEY` | Anthropic key. |
| `GEMINI_API_KEY` / `GOOGLE_API_KEY` | Gemini key. |

Keys are read from the environment, never from arguments.

## Timecodes and clipping

`--timestamps` prefixes cues with `[hh:mm:ss]` and asks the model to keep those
times when it cites a moment. `--from` / `--to` slice the transcript, not the
video; the downloaded VTT remains complete.

The parser also inserts synthetic markers every **15 minutes**. This interval is
not configurable in 0.5.0. `--timestamps` adds cue-level times; it does not change
the marker interval.

## Chunking

Long transcripts are split by default when they exceed `--chunk-tokens` (default
6000). Use `--no-chunk` to send one request, or lower the budget for a small
context window. See [Chunking & token budget](chunking.md).

## Doctor

```powershell
beesum-min doctor
beesum-min doctor --json
beesum-min doctor --check-updates
```

Checks yt-dlp, deno, temp, Ollama, and the selected provider's key. Update checks
are opt-in and never download anything.

## Related

- [JSON output](json-output.md)
- [API providers](api-providers.md)
- [Prompts](prompts.md)
- [Subtitle languages](languages.md)
- [Benchmarks](benchmarks.md)
