# CLI

```powershell
beesum-min "https://www.youtube.com/watch?v=..."
beesum-min --local-vtt captions.vtt --timestamps
Get-Content captions.vtt | beesum-min --stdin --input vtt
```

Progress goes to stderr, the result to stdout, so pipes keep working. On a real
terminal the CLI also draws a stage spinner and a table of raw versus cleaned
size. `--json`, `--jsonl`, `--batch`, `--stdin`, and redirected output turn that
UI off.

## Flags

| Flag | Meaning |
| --- | --- |
| `--provider` | `transcript-only`, `ollama`, `openai`, `anthropic`, `gemini` |
| `--style` | `historian`, `programmer`, `neutral` |
| `--format` | `markdown`, `plaintext`, `mindmap` |
| `--local-vtt <path>` | Parse a local WebVTT file instead of downloading |
| `--stdin` | Read the transcript from stdin; `--input text\|vtt` |
| `--batch <file>` | One URL per line, `--jsonl` for one object per line |
| `--json` | One JSON object on stdout |
| `--from`, `--to` | Clip by transcript time: `ss`, `mm:ss`, `hh:mm:ss` |
| `--timestamps` | `[hh:mm:ss]` cue markers in the text and the prompt |
| `--sub-langs` | Subtitle selectors, for example `ru,en`. Default `en` |
| `--instructions` | Append text to the built prompt |
| `--prompt-file` | Replace the whole system prompt |
| `--save-vtt`, `--save-transcript` | Keep the subtitles and the clipped text |
| `-o`, `--output` | Write the result to a file |
| `--chunk-tokens`, `--no-chunk` | Chunk budget (default 6000) or no chunking |
| `--token-counter <id>` | `heuristic`, `calibrated`, `ollama`, `auto` (default `auto`) |
| `--no-cache`, `--refresh` | Disable, or ignore-and-rewrite, the transcript/summary caches |
| `--whisper`, `--whisper-model`, `--whisper-lang`, `--whisper-args` | Whisper fallback for videos without subtitles |
| `--max-tokens` | Output limit for cloud providers (default 1024) |
| `--ollama-url`, `--ollama-model` | Ollama endpoint and model |
| `--api-url`, `--api-model`, `--api-key-env` | Cloud provider overrides |
| `--yt-dlp`, `--yt-dlp-args` | yt-dlp path and extra arguments |
| `--proxy`, `--cookies-file`, `--cookies-from-browser`, `--js-runtime` | Passed to yt-dlp |
| `doctor`, `--check-updates`, `--version`, `-h` | Diagnostics and help |

Exit codes: `0` success, `1` runtime failure, `2` invalid arguments, `130`
cancelled with Ctrl+C. With `--json` a failed run still writes the object and
returns `1`.

## Timecodes

`--timestamps` prefixes every cue with `[hh:mm:ss]` and asks the model to keep
those times when it cites a moment. The parser also drops a marker every 15
minutes; that interval is fixed in 0.5.0.

`--from` and `--to` cut the transcript, not the video. The downloaded VTT stays
complete, and `--save-vtt` keeps it.

```powershell
beesum-min "https://www.youtube.com/watch?v=..." `
  --from 34:12 --to 40:00 --timestamps --save-vtt lecture.vtt
```

## Subtitle languages

```powershell
beesum-min "..." --sub-langs ru,en
beesum-min "..." --sub-langs all
```

The default is `en`. The first language in the list wins when yt-dlp writes
several files. `en` also matches `en-US` and other `en-` variants. If nothing
matches, the first downloaded file is used and the result's `language` field
says what you got.

Avoid `en.*` in scripts. YouTube exposes dozens of auto-translated tracks under
that selector, which turns one request into a burst and gets HTTP 429.

This is subtitle selection, not translation. Prompt-based translation is not
implemented.

## Prompts

`--style` picks one of three built-in prompts: `historian`, `programmer`,
`neutral`. `--format` picks the shape: `markdown`, `plaintext`, or `mindmap`
(a nested list that gets wrapped into a Mermaid mindmap).

Both are shortcuts. The real knobs are:

```powershell
beesum-min "..." --instructions "Five bullets, no preamble, keep the numbers."
beesum-min "..." --prompt-file examples\prompts\tech-lead.md
```

`--instructions` appends to the built prompt. `--prompt-file` replaces the whole
system prompt, and `--style` / `--format` stop shaping it. The transcript is
still sent separately as the user message, so never paste it into a prompt file.

With chunking on, a full `--prompt-file` is used for every chunk and for the
final combination, so it has to make sense for a partial summary too.
`--instructions` apply to the final combination only.

Samples in `examples/prompts/`: `tech-lead.md`, `eli5.md`, `meeting-notes.md`.
Write what to leave out. "Summarize" is not an instruction; "five bullets, no
preamble" is.

## Stdin and batch

```powershell
Get-Content .\transcript.txt | beesum-min --stdin --input text --format markdown
Get-Content .\captions.vtt | beesum-min --stdin --input vtt --json
beesum-min --batch urls.txt --jsonl > results.jsonl
```

`--input` defaults to `text`. Batch files skip blank lines and `#` comments.
Everything the CLI accepts over stdin is described in
[JSON output](json-output.md), and the piping side in [Interop](interop.md).

## Environment

| Variable | Meaning |
| --- | --- |
| `BEESUM_LANG` | `en` or `ru` for the CLI and TUI text |
| `BEESUM_NO_TUI` | `1` disables the spinner and the size table |
| `BEESUM_OLLAMA_NUM_CTX` | Ollama context window, default 8192 |
| `BEESUM_ALLOW_PRIVATE_URLS` | `1` allows loopback and private URLs |
| `OPENAI_API_KEY`, `ANTHROPIC_API_KEY`, `GEMINI_API_KEY` | Cloud keys |

Keys are read from the environment only. Arguments end up in shell history.

## Chunking

Transcripts over `--chunk-tokens` are split, summarized in parts, and combined.
See [Chunking](chunking.md).

## Caches and whisper

The transcript and summary caches are on by default; `--no-cache` disables them
and `--refresh` ignores existing entries. `--whisper <path>` enables the
no-subtitles fallback (requires `ffmpeg`). These are `extended`-branch
experiments; see [extended](extended.md).
