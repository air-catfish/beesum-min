# MCP server

`beesum-mcp` speaks MCP over stdio by default, and over Streamable HTTP with
`--http`. The default tool set is `get_transcript`, which returns clean
timestamped text so the calling model can do its own reading. When
`BEESUM_PROVIDER` names a real provider, `summarize_url` and
`summarize_transcript` appear too and run the same pipeline as the CLI.

```powershell
dotnet tool install -g beesum-mcp
```

## Clients

Every client needs the server command and the environment. Set
`BEESUM_PROVIDER` to `transcript-only` when you do not run Ollama.

Claude Desktop, in `claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "beesum": {
      "command": "beesum-mcp",
      "env": {
        "BEESUM_PROVIDER": "ollama",
        "BEESUM_OLLAMA_MODEL": "gemma3:4b",
        "BEESUM_COOKIES_FROM_BROWSER": "firefox"
      }
    }
  }
}
```

Cursor, in `mcp.json`:

```json
{
  "mcpServers": {
    "beesum": {
      "command": "beesum-mcp",
      "env": {
        "BEESUM_PROVIDER": "ollama",
        "BEESUM_OLLAMA_MODEL": "gemma3:4b",
        "BEESUM_COOKIES_FROM_BROWSER": "firefox"
      }
    }
  }
}
```

Claude Code:

```powershell
claude mcp add beesum -e BEESUM_PROVIDER=ollama -e BEESUM_OLLAMA_MODEL=gemma3:4b -e BEESUM_COOKIES_FROM_BROWSER=firefox -- beesum-mcp
```

Generic Streamable HTTP client: start the server with the environment set, then
point the client at `POST /mcp`.

```powershell
$env:BEESUM_PROVIDER = 'ollama'
$env:BEESUM_OLLAMA_MODEL = 'gemma3:4b'
$env:BEESUM_COOKIES_FROM_BROWSER = 'firefox'
$env:BEESUM_HTTP_TOKEN = '<token>'
beesum-mcp --http --port 8080
```

```json
{
  "mcpServers": {
    "beesum": {
      "type": "streamable-http",
      "url": "http://127.0.0.1:8080/mcp",
      "headers": { "Authorization": "Bearer <token>" }
    }
  }
}
```

## If it fails

- `HTTP Error 429: Too Many Requests`: YouTube rate limited the request. Set
  `BEESUM_COOKIES_FROM_BROWSER=firefox`, or `BEESUM_COOKIES_FILE` with a Netscape
  `cookies.txt`, and restart the server. A proxy via `BEESUM_PROXY` also helps.
- `yt-dlp not found`: install yt-dlp or set `BEESUM_YTDLP_PATH` to the
  executable.
- Empty transcript: the video has no captions in the requested language. Try
  `lang` or `BEESUM_SUB_LANGS`, for example `ru,en`.

## Check the setup

```powershell
beesum-mcp --doctor
```

`--doctor` checks yt-dlp discovery, the transcript cache directory, and the
configured provider, then prints the same summary shape as `beesum-min doctor`.

## Tools

`get_transcript` takes `url` (any site yt-dlp supports), optional `start` /
`end` clip times, optional `lang`, and `offset` / `limit` for long transcripts
(default 12000 characters, max 20000). Long results end with the `offset` to
ask for next.

`summarize_url` takes `url` plus the same knobs as the CLI prompt: `style`,
`format`, `instructions`, `prompt`, `timestamps`, `lang`, `provider`.
`summarize_transcript` takes `text` and `input_format` (`text` or `vtt`)
instead of a URL.

Results are one text block. Expected failures come back as `isError: true` with
the pipeline's message, so an agent does not have to read stderr.

Tool URLs are model-controlled, so they are validated before yt-dlp sees them:
`http`/`https` only, no embedded credentials, and loopback, private, link-local,
and cloud-metadata addresses are blocked unless `BEESUM_ALLOW_PRIVATE_URLS=1`.

## Environment

| Variable | Default | Purpose |
| --- | --- | --- |
| `BEESUM_PROVIDER` | `transcript-only` | Provider id for the summarize tools |
| `BEESUM_OLLAMA_URL` | `http://localhost:11434` | Ollama endpoint |
| `BEESUM_OLLAMA_MODEL` | `llama3.2` | Ollama model |
| `BEESUM_OLLAMA_NUM_CTX` | `8192` | Ollama context window |
| `BEESUM_MAX_TOKENS` | `1024` | Output limit for cloud providers |
| `BEESUM_SUB_LANGS` | `en` | Subtitle languages |
| `BEESUM_PROXY` | unset | Passed to yt-dlp as `--proxy` |
| `BEESUM_COOKIES_FROM_BROWSER` | unset | Passed to yt-dlp as `--cookies-from-browser`, for example `firefox` |
| `BEESUM_COOKIES_FILE` | unset | Passed to yt-dlp as `--cookies`; wins when both are set |
| `BEESUM_YTDLP_PATH` | unset | Explicit yt-dlp executable |
| `BEESUM_HTTP_TOKEN` | unset | Bearer token for `--http` |
| `BEESUM_ALLOW_PRIVATE_URLS` | unset | `1` allows private and loopback URLs |
| `OPENAI_API_KEY`, `ANTHROPIC_API_KEY`, `GEMINI_API_KEY` | unset | Enable the cloud providers |

`BEESUM_OPENAI_URL`, `BEESUM_ANTHROPIC_URL`, and `BEESUM_GEMINI_URL` override the
endpoints, and the matching `_MODEL` variables override the model names. Keys
are read from the server environment, never from tool arguments.

Cookies and their values are never logged. A cookies file and a browser source
can both be set; the file wins and the server prints one warning to stderr.

## HTTP transport

Some clients cannot spawn a process. `--http` serves the same tools at
`POST /mcp`.

```powershell
beesum-mcp --http --port 8080

$env:BEESUM_HTTP_TOKEN = '<token>'
beesum-mcp --http --bind 0.0.0.0 --port 8080
```

`--port` defaults to 8080 and `--bind` to `127.0.0.1`. A non-loopback bind
requires a token; `--http-token` sets it, the environment variable is safer.
Requests must then send `Authorization: Bearer <token>`. Bodies are capped at
1 MiB and one request at 10 minutes.

The transport is stateless: no session id, `GET` and `DELETE` return `405`, and
notifications get `202`. The server speaks plain HTTP, so put TLS in front if it
is reachable from anywhere but localhost.

```bash
curl -s http://127.0.0.1:8080/mcp \
  -H 'Content-Type: application/json' \
  -H 'Accept: application/json' \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
```

## Protocol

Newline-delimited JSON-RPC 2.0 on stdio, one JSON message per POST over HTTP.
Methods: `initialize`, `ping`, `shutdown`, `tools/list`, `tools/call`. Protocol
versions `2024-11-05`, `2025-03-26`, `2025-06-18`. No resources, prompts,
sampling, or server-initiated messages. Logs go to stderr, stdout carries
protocol traffic only.

## Try it by hand

```bash
printf '%s\n' \
  '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"shell","version":"1"}}}' \
  '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"get_transcript","arguments":{"url":"https://www.youtube.com/watch?v=jJe26awUBSU"}}}' \
  | beesum-mcp
```
