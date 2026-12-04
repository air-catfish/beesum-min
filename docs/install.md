# Install

## .NET tool

Requires the .NET 10 runtime.

```powershell
dotnet tool install -g beesum-min
dotnet tool install -g beesum-mcp
```

## Library

```powershell
dotnet add package Beesum.Core
dotnet add package Beesum.Testing   # test projects
```

See [embedding.md](embedding.md) for the facade, DI, and custom providers.

## Docker

```bash
docker run --rm -v "$PWD:/out" ghcr.io/air-catfish/beesum-min:latest \
  "https://www.youtube.com/watch?v=..." -o /out/summary.md
```

The image includes `yt-dlp` and `deno`. The same release publishes the MCP server
as the `mcp` tag:

```bash
docker run --rm -p 127.0.0.1:8080:8080 \
  -e BEESUM_HTTP_TOKEN='<long random token>' \
  ghcr.io/air-catfish/beesum-min:mcp \
  --http --bind 0.0.0.0 --port 8080
```

## From source

```powershell
dotnet build beesum-min.slnx -c Release
dotnet run --project src\Beesum.Min.Cli -- --local-vtt samples\demo\talk.vtt
```

`yt-dlp` must be in `PATH`, in `tools/` next to the executable, or passed with
`--yt-dlp`.

## Check the environment

```powershell
beesum-min doctor
beesum-min doctor --check-updates
```
