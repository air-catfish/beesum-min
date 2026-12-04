# Install

## Prerequisites

| Requirement | Needed for | Notes |
| --- | --- | --- |
| [.NET 10 runtime](https://dotnet.microsoft.com/download) | Running the tools | The SDK is only needed to build from source. |
| [yt-dlp](https://github.com/yt-dlp/yt-dlp) | Downloading subtitles | Required for URL runs; tests and local `.vtt` runs do not need it. |
| [Deno](https://deno.com/) or another yt-dlp JS runtime | YouTube challenges | Optional, but recommended when yt-dlp asks for a JavaScript runtime. |
| [Ollama](https://ollama.com/) | `--provider ollama` | Optional; not used by `transcript-only`. |

Install yt-dlp with the package manager you already use:

```powershell
winget install yt-dlp.yt-dlp   # Windows
brew install yt-dlp            # macOS
pip install -U yt-dlp          # Linux / cross-platform
```

Or download the official executable from the
[yt-dlp releases page](https://github.com/yt-dlp/yt-dlp/releases) and put it in
one of these places:

1. `PATH`;
2. `tools/yt-dlp` or `tools/yt-dlp.exe` next to the beesum-min executable;
3. an explicit path via `--yt-dlp`.

```powershell
beesum-min doctor
beesum-min "https://www.youtube.com/watch?v=..." --yt-dlp C:\tools\yt-dlp.exe
```

## .NET tool

```powershell
dotnet tool install -g beesum-min
dotnet tool install -g beesum-mcp   # optional MCP server
```

## Library

```powershell
dotnet add package Beesum.Core
dotnet add package Beesum.Testing   # test projects
```

See [embedding.md](embedding.md) for the facade, DI, custom providers, and test
doubles. Both libraries ship with the same version as the tools.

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

## Check the environment

```powershell
beesum-min doctor
beesum-min doctor --json
beesum-min doctor --check-updates
```

`doctor` checks yt-dlp, deno, writable temp storage, Ollama, and the selected
provider's key. Update checks are opt-in and never download anything.

## Next

- [CLI](cli.md)
- [MCP](mcp.md)
- [Library](embedding.md)
- [Troubleshooting](troubleshooting/vstest-low-integrity.md)
