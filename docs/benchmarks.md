# Benchmarks

These are measured cleanup numbers from real `--json` runs on **2026-12-04**.
They describe how much text the parser removes before a model sees it. They are
not model-quality benchmarks.

## Real captions

| Source | Raw → clean characters | Saved | Estimated raw → clean tokens |
| --- | ---: | ---: | ---: |
| YouTube auto captions (25:41) | 199,338 → 19,645 | 90.1 % | 66,446 → 6,549 |
| YouTube manual captions (9:51) | 15,078 → 10,174 | 32.5 % | 5,026 → 3,392 |
| TED talk (18:32) | 29,678 → 15,990 | 46.1 % | 9,893 → 5,330 |
| Bundled auto-caption sample | 4,266 → 529 | 87.6 % | 1,422 → 177 |

The token estimate is `(characters + 2) / 3`, the same rough heuristic used by the
chunker. It deliberately over-estimates Latin text and is not a model tokenizer.
Use the `stats` object in `--json` to measure your own videos instead of relying
on these samples.

## What the cleanup does

- strips WebVTT inline markup and timing tags;
- decodes HTML entities;
- removes duplicated text from YouTube's rolling caption windows;
- discards cues shorter than 100 ms;
- inserts a `[hh:mm:ss]` synthetic marker every 15 minutes.

Auto-generated captions benefit most because they repeat the previous line while
the next line is still being spoken. Manual captions mostly lose markup and
timing metadata.

## What it does not do

- No filler-word removal (`um`, `uh`, `you know`, `like`).
- No configurable marker interval.
- No video chapter metadata or chapter selection.
- No transcript cache in the pipeline.

See [Roadmap & scope](roadmap.md) for the feature boundary.

## Chunking cost

Chunking changes cost, not the cleanup ratio. Every chunk is a provider call, and
`--json` sums `usage` across calls. Lower `--chunk-tokens` creates more calls and
more overhead; `--no-chunk` avoids the split but can overflow the model context.
See [Chunking & token budget](chunking.md).

## Reproduce a measurement

```powershell
beesum-min "https://www.youtube.com/watch?v=..." --json -o result.json
Get-Content result.json | ConvertFrom-Json | Select-Object -ExpandProperty stats
```

For an offline check, use the bundled auto-caption sample:

```powershell
beesum-min --local-vtt samples\demo\auto-captions.vtt --json
```

Record the video duration, caption type (manual vs auto), language, `yt-dlp`
version, and the selected provider. Do not compare a 25-minute auto-caption run
with a 10-minute manual one as if they were the same workload.

## Release history

- v0.3.0 introduced the measured `stats` object and the token-savings table.
- v0.5.0 kept the cleanup behavior and added the library/embedding surface.

The full set of measurements is in the [v0.3.0 release notes](release-notes/v0.3.0.md).
