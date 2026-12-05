# Chunking

Providers have input limits. Instead of failing on a two-hour lecture, the
pipeline splits the transcript, summarizes the parts, and combines them.

Chunking is on by default and triggers when the estimate passes `ChunkTokens`
(6000). The estimate is characters divided by three. That over-counts English,
which costs one extra chunk and avoids a context overflow.

```powershell
beesum-min "..." --chunk-tokens 4000
beesum-min "..." --no-chunk
```

```csharp
services.AddBeesum(o => o.ChunkTokens = 4000);
```

## How it works

1. The transcript is cut on segment boundaries, falling back to word boundaries
   for an oversized segment. Each chunk gets a fixed part-summary instruction:
   keep names, numbers, decisions, conclusions.
2. The parts are combined using the real style, format, and instructions. If the
   parts still exceed the budget they are grouped again, up to three levels.
3. The result carries the final text, summed `Usage`, total `Duration`, and the
   model reported by the last call.

A failed chunk fails the run with `Chunk <i>/<n> failed: ...`. Incomplete input
is never combined silently.

## Cost

Every chunk is a provider call. With a cloud API that is more tokens and more
money; `usage` in `--json` shows the total. With `transcript-only` nothing
leaves the machine, and that path does not chunk at all.

A `--prompt-file` applies to both phases, so it has to make sense for a partial
summary. `--instructions` apply to the final combination only.

## Limitations

- The estimate is not a tokenizer. Unusual languages can be under-counted.
- Summaries do not keep timestamps; chunks carry them only as metadata.
- There is no retry with a smaller chunk if a provider rejects one.
