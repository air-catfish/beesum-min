# Install

The current release is 0.5.0.

## Requirements

The .NET 10 runtime. `yt-dlp` for URL runs; local `.vtt` files do not need it.
Ollama only for `--provider ollama`. Deno when yt-dlp asks for a JavaScript
runtime on YouTube.

```powershell
winget install yt-dlp.yt-dlp   # Windows
brew install yt-dlp            # macOS
pip install -U yt-dlp          # Linux / cross-platform
```

beesum-min looks for `yt-dlp` in `PATH`, in `tools/` next to the executable, and
last in `--yt-dlp <path>`.

## Tools

```powershell
dotnet tool install -g beesum-min
dotnet tool install -g beesum-mcp
```

## Library

```powershell
dotnet add package Beesum.Core
dotnet add package Beesum.Testing
```

The libraries ship with the same version as the tools. See
[embedding.md](embedding.md).

## Docker

```bash
docker run --rm -v "$PWD:/out" ghcr.io/air-catfish/beesum-min:latest \
  "https://www.youtube.com/watch?v=..." -o /out/summary.md
```

The image carries `yt-dlp` and `deno`. The release publishes the MCP server as
the `mcp` tag:

```bash
docker run --rm -p 127.0.0.1:8080:8080 \
  -e BEESUM_HTTP_TOKEN='<long random token>' \
  ghcr.io/air-catfish/beesum-min:mcp \
  --http --bind 0.0.0.0 --port 8080
```

Inside the container `--cookies-from-browser` cannot work. Mount a `cookies.txt`
and pass `--cookies-file`.

## From source

```powershell
dotnet build beesum-min.slnx -c Release
dotnet run --project src\Beesum.Min.Cli -- --local-vtt samples\demo\talk.vtt
```

## Check the environment

```powershell
beesum-min doctor
beesum-min doctor --json
```

`doctor` checks yt-dlp, deno, writable temp storage, Ollama, and the key for the
selected provider. `--check-updates` is opt-in and never downloads anything.
