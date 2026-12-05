# beesum-min — extended

The `extended` branch carries three opt-in experiments on top of the stable
`main` line. **`main` remains the supported surface**; everything here is
experimental, pre-release, and may change or disappear.

## The three experiments

1. **Real token counting** — `--token-counter heuristic|calibrated|ollama|auto`.
   The fixed `characters / 3` heuristic is replaced by a pluggable `ITokenCounter`:
   a *calibrated* counter that corrects its ratio from the provider's real
   `prompt_tokens` after the first call, and an *ollama* counter that uses
   Ollama's `/api/tokenize` endpoint.
2. **Caches** — the transcript cache is now wired into the pipeline, and a new
   summary cache stores finished summaries under `summaries/` next to
   `transcripts/`. `--no-cache` disables both, `--refresh` ignores them (and still
   rewrites them).
3. **Whisper fallback** — when a video has no subtitles, `--whisper` runs a local
   whisper binary on the extracted audio instead of failing. Needs `ffmpeg`.

Everything is opt-in: with no new flags the output is byte-identical to `main`,
and `--json` only grows (no field is renamed or removed).

## Who this is for

People who want to try the experiments before they (maybe) land in a release, and
people who are comfortable running pre-release software from a private feed.

## Nightly install

Nightlies are pushed to GitHub Packages, not nuget.org. Add the feed once:

```bash
dotnet nuget add source "https://nuget.pkg.github.com/air-catfish/index.json" \
  --name github --username air-catfish --password "<PAT with read:packages>"
```

Then install the latest nightly tool:

```bash
dotnet tool install -g beesum-min --add-source github --prerelease
```

Full feed setup and the current version scheme are in
[docs/extended.md](docs/extended.md).

## More

- [extended.md](docs/extended.md) — flags, defaults, cache locations, whisper, feed setup
- [cli.md](docs/cli.md) — the CLI
- [chunking.md](docs/chunking.md) — token counters and chunking
