# Benchmarks

Measured cleanup, not model quality. Every row is a real `--json` run.

| Source | Raw → clean characters | Saved | Estimated tokens |
| --- | ---: | ---: | ---: |
| YouTube auto captions, 25:41 | 199,338 → 19,645 | 90.1% | 66,446 → 6,549 |
| Philosophy lecture, auto captions, 44:52 | 398,499 → 35,719 | 91.0% | 132,833 → 11,907 |
| TED talk, 18:32 | 29,678 → 15,990 | 46.1% | 9,893 → 5,330 |
| YouTube manual captions, 9:51 | 15,078 → 10,174 | 32.5% | 5,026 → 3,392 |
| Bundled sample, auto captions | 4,266 → 529 | 87.6% | 1,422 → 177 |

Auto-captions shrink the most. Most of the raw file is the previous line
repeated while the next one is spoken. Manual captions only lose markup and
timing, so a third is normal.

The token column is `(characters + 2) / 3`, the same rough estimate the chunker
uses. It is not a model tokenizer, and it over-counts English. Use the `stats`
object in `--json` to measure your own files.

## What the cleanup does

- strips WebVTT markup and timing tags;
- decodes HTML entities;
- removes the duplicated text from YouTube's rolling caption windows;
- drops cues shorter than 100 ms;
- inserts a `[hh:mm:ss]` marker every 15 minutes.

It does not remove filler words, and it does not read chapter metadata. See
[Roadmap](roadmap.md).

## Reproduce

```powershell
beesum-min "https://www.youtube.com/watch?v=..." --json -o result.json
(Get-Content result.json | ConvertFrom-Json).stats
```

Offline, with the bundled sample:

```powershell
beesum-min --local-vtt samples\demo\auto-captions.vtt --json
```

Record the duration, caption type, language, yt-dlp version, and provider when
you compare runs. A 25-minute auto-caption run and a 10-minute manual run are
not the same workload.

## Chunking cost

Chunking changes cost, not the cleanup ratio. Every chunk is one provider call,
and `--json` sums `usage` across them. A lower `--chunk-tokens` means more calls
and more prompt overhead. See [Chunking](chunking.md).
