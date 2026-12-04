# MCP server

`beesum-mcp` is a small Model Context Protocol server. By default it speaks
newline-delimited JSON-RPC over stdio; `--http` serves the same tools over the
Streamable HTTP transport. Its main tool,
`get_transcript`, downloads subtitles from any site yt-dlp supports (YouTube,
Vimeo, TED, Twitch, …) and returns clean, timestamped text so the calling model
can summarize it itself. When `BEESUM_PROVIDER` selects a real LLM provider, two
more tools appear: `summarize_url` and `summarize_transcript`, which run the same
pipeline as the CLI.

## Install and configure

```powershell
dotnet tool install -g beesum-mcp
```

Claude Desktop / Cursor / any MCP client:

```json
{
  "mcpServers": {
    "beesum-min": {
      "command": "beesum-mcp",
      "env": {
        "BEESUM_PROVIDER": "transcript-only",
        "BEESUM_PROXY": "socks5://127.0.0.1:1080"
      }
    }
  }
}
```

Remove `BEESUM_PROXY` unless you need one. `BEESUM_PROVIDER` defaults to
`transcript-only`.

## Tools

With the default `transcript-only` provider the server lists only `get_transcript`.
`summarize_url` and `summarize_transcript` are listed (and callable) only when
`BEESUM_PROVIDER` is set to `ollama`, `openai-compatible` (alias `openai`),
`anthropic` (alias `claude`) or `gemini` (alias `google`).
Calling them without a provider returns an error that points to `get_transcript`.

### `get_transcript`

| Argument | Type | Meaning |
| --- | --- | --- |
| `url` | string, required | Video URL supported by yt-dlp: YouTube, Vimeo, TED, Twitch, and many others. |
| `start`, `end` | string | Optional clip range: `ss`, `mm:ss` or `hh:mm:ss`. |
| `lang` | string | Optional subtitle language code(s), comma-separated (up to 5), e.g. `ru` or `ru,en`. Defaults to `BEESUM_SUB_LANGS`. A missing language returns the languages the video does have. |
| `offset` | integer | Character offset into the transcript (default 0). |
| `limit` | integer | Maximum characters to return, 1-20000 (default 12000). |

The result is timestamped text marked as untrusted content. When the transcript is
longer than `limit`, the result ends with the `offset` to request next.

### `summarize_url`

| Argument | Type | Meaning |
| --- | --- | --- |
| `url` | string, required | Video URL supported by yt-dlp. |
| `lang` | string | Optional subtitle language code(s), comma-separated (up to 5), for example `ru` or `ru,en`. Defaults to `BEESUM_SUB_LANGS`. |
| `style` | `historian` \| `programmer` \| `neutral` | Built-in prompt shortcut. |
| `format` | `markdown` \| `plaintext` \| `mindmap` | Output format. |
| `instructions` | string | Extra instructions appended to the prompt. |
| `timestamps` | boolean | Prefix cues with `[hh:mm:ss]` and ask the model to keep them. |
| `prompt` | string | Full system prompt; replaces style/format. |
| `provider` | string | Provider id, overrides `BEESUM_PROVIDER`. |

### `summarize_transcript`

| Argument | Type | Meaning |
| --- | --- | --- |
| `text` | string, required | Plain text or WebVTT. |
| `input_format` | `text` \| `vtt` | Default `text`. |
| `style`, `format`, `instructions`, `prompt`, `provider`, `timestamps` | | Same as above. |

Tool results are a single text content block with the summary. Expected failures
(`isError: true`) carry the pipeline's error message, so the agent does not need
to parse stderr.

## Environment

| Variable | Default | Purpose |
| --- | --- | --- |
| `BEESUM_PROVIDER` | `transcript-only` | Default provider id. |
| `BEESUM_OLLAMA_URL` | `http://localhost:11434` | Ollama base URL. |
| `BEESUM_OLLAMA_MODEL` | `llama3.2` | Ollama model. |
| `BEESUM_OLLAMA_NUM_CTX` | `8192` | Ollama context window in tokens. |
| `BEESUM_MAX_TOKENS` | `1024` | Output token limit for cloud providers. |
| `BEESUM_PROXY` | unset | Passed to yt-dlp as `--proxy`. |
| `BEESUM_SUB_LANGS` | `en` | Comma-separated subtitle languages. |
| `BEESUM_HTTP_TOKEN` | unset | Bearer token for `--http`; required when binding a non-loopback address. |
| `BEESUM_ALLOW_PRIVATE_URLS` | unset | Set to `1` to allow loopback, private and local-network URLs (blocked by default). |
| `OPENAI_API_KEY` | unset | Enables the OpenAI-compatible provider. |
| `BEESUM_OPENAI_URL` / `BEESUM_OPENAI_MODEL` | OpenAI / `gpt-4o-mini` | Override endpoint. |
| `ANTHROPIC_API_KEY` | unset | Enables Anthropic. |
| `BEESUM_ANTHROPIC_URL` / `BEESUM_ANTHROPIC_MODEL` | Anthropic / `claude-sonnet-4-5` | Override endpoint. |
| `GEMINI_API_KEY` / `GOOGLE_API_KEY` | unset | Enables Gemini. |
| `BEESUM_GEMINI_URL` / `BEESUM_GEMINI_MODEL` | Google API / `gemini-2.5-flash` | Override endpoint. |

API keys are read from the server environment only; they never appear in tool
arguments or protocol messages.

## HTTP transport (Streamable HTTP)

Some clients cannot spawn a stdio process. `beesum-mcp --http` serves the same
tools at `POST /mcp` using the MCP Streamable HTTP transport
(protocol versions `2024-11-05`, `2025-03-26` and `2025-06-18`). stdio remains
the default.

```powershell
# Loopback only, no token (same trust model as stdio).
beesum-mcp --http --port 8080

# Token-protected; needed when the listener is reachable from another interface.
$env:BEESUM_HTTP_TOKEN = '<long random token>'
beesum-mcp --http --bind 0.0.0.0 --port 8080
```

| Flag | Default | Meaning |
| --- | --- | --- |
| `--http` | off | Enable Streamable HTTP. |
| `--port` | `8080` | TCP port. |
| `--bind` | `127.0.0.1` | IP address to listen on. Non-loopback binds require a token. |
| `--http-token` | `BEESUM_HTTP_TOKEN` | Bearer token. Prefer the environment variable so it does not show up in the process list. |

The transport is stateless: no `Mcp-Session-Id` is issued, and `GET`/`DELETE`
return `405` because this server has no server-initiated messages. A POST carries
one JSON-RPC message and returns `application/json`; notifications return `202`.
When a token is configured, every request must send
`Authorization: Bearer <token>`. `Origin` must be loopback when present, and
`Host` is checked when the listener itself is loopback. Request bodies are
capped at 1 MiB and per-request work at 10 minutes.

```bash
curl -s http://127.0.0.1:8080/mcp \
  -H "Authorization: Bearer $BEESUM_HTTP_TOKEN" \
  -H 'Content-Type: application/json' \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"curl","version":"1"}}}'
```

A Streamable HTTP client config looks like this (the exact shape depends on the
client; some call the transport `http`):

```json
{
  "mcpServers": {
    "beesum-min": {
      "type": "streamable-http",
      "url": "http://127.0.0.1:8080/mcp",
      "headers": { "Authorization": "Bearer <token>" }
    }
  }
}
```

Docker (the release image publishes both the CLI as `latest` and the MCP server
as `mcp`):

```bash
docker run --rm -p 127.0.0.1:8080:8080 \
  -e BEESUM_HTTP_TOKEN='<long random token>' \
  ghcr.io/air-catfish/beesum-min:mcp \
  --http --bind 0.0.0.0 --port 8080
```

The container binds `0.0.0.0` internally, so a token is mandatory; the `-p`
mapping keeps it on loopback on the host. The server speaks plain HTTP: if you
expose it beyond loopback, terminate TLS in a reverse proxy and keep a token on.

## Protocol

- newline-delimited JSON-RPC 2.0 on stdio; stateless JSON request/response on
  `POST /mcp` with `--http`;
- `initialize`, `ping`, `shutdown`, `tools/list`, `tools/call`;
- supported protocol versions: `2024-11-05`, `2025-03-26`, `2025-06-18`;
- stdout carries protocol messages only; logs go to stderr;
- no resources, prompts, sampling, or server-initiated messages.

Tool arguments are model-controlled, so URLs are validated before they reach
yt-dlp: only `http`/`https` is accepted, embedded credentials are rejected, and
loopback, private, link-local and cloud-metadata addresses are blocked unless
`BEESUM_ALLOW_PRIVATE_URLS=1` is set. The server is meant for a local MCP client:
one process, one user, one session.

## Try it by hand

```bash
printf '%s\n' \
  '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"shell","version":"1"}}}' \
  '{"jsonrpc":"2.0","id":2,"method":"tools/list"}' \
  '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"get_transcript","arguments":{"url":"https://www.youtube.com/watch?v=VIDEO_ID"}}}' \
  | beesum-mcp
```
