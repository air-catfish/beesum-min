# MCP server

`beesum-mcp` is a small Model Context Protocol server over stdio. Its main tool,
`get_transcript`, downloads subtitles from any site yt-dlp supports (YouTube, VK,
Rutube, Twitch, Vimeo, …) and returns clean, timestamped text so the calling model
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
`BEESUM_PROVIDER` is set to `ollama`, `openai-compatible`, `anthropic` or `gemini`.
Calling them without a provider returns an error that points to `get_transcript`.

### `get_transcript`

| Argument | Type | Meaning |
| --- | --- | --- |
| `url` | string, required | Video URL supported by yt-dlp: YouTube, VK, Rutube, Twitch, Vimeo, and many others. |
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
| `BEESUM_PROXY` | unset | Passed to yt-dlp as `--proxy`. |
| `BEESUM_SUB_LANGS` | `en` | Comma-separated subtitle languages. |
| `BEESUM_ALLOW_PRIVATE_URLS` | unset | Set to `1` to allow loopback, private and local-network URLs (blocked by default). |
| `OPENAI_API_KEY` | unset | Enables the OpenAI-compatible provider. |
| `BEESUM_OPENAI_URL` / `BEESUM_OPENAI_MODEL` | OpenAI / `gpt-4o-mini` | Override endpoint. |
| `ANTHROPIC_API_KEY` | unset | Enables Anthropic. |
| `GEMINI_API_KEY` / `GOOGLE_API_KEY` | unset | Enables Gemini. |

API keys are read from the server environment only; they never appear in tool
arguments or protocol messages.

## Protocol

- newline-delimited JSON-RPC 2.0 on stdio;
- `initialize`, `ping`, `shutdown`, `tools/list`, `tools/call`;
- supported protocol versions: `2024-11-05`, `2025-03-26`, `2025-06-18`;
- stdout carries protocol messages only; logs go to stderr;
- no resources, prompts, sampling, or HTTP transport.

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
