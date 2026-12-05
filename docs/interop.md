# Interop

Three ways to use beesum-min from something that is not a terminal.

## HTTP instead of stdio

`beesum-mcp --http` serves the same tools over Streamable HTTP, so a Python,
Go, or Node caller needs no .NET on its side. Run it once, keep the port on
loopback, and put a token on it when anything else can reach the port.

```bash
beesum-mcp --http --port 8787
```

```bash
curl -s http://127.0.0.1:8787/mcp \
  -H 'Content-Type: application/json' \
  -H 'Accept: application/json' \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"get_transcript","arguments":{"url":"https://www.youtube.com/watch?v=VIDEO_ID","limit":4000}}}'
```

The reply is one JSON-RPC object with the cleaned transcript in
`result.content[0].text`. Details of the transport are in [MCP](mcp.md).

## Pipes

The CLI reads a transcript from stdin, so a wrapper script is not needed:

```powershell
Get-Content .\transcript.txt | beesum-min --stdin --input text --format markdown
Get-Content .\captions.vtt | beesum-min --stdin --input vtt --json
```

Clips and saves stay explicit. Nothing is written to a hidden library:

```powershell
beesum-min "https://www.youtube.com/watch?v=..." `
  --from 00:12:34 --to 00:18:00 --timestamps `
  --save-vtt clip.vtt --save-transcript clip.md -o notes.md --no-save-prompt
```

Without the save flags an interactive run asks once per file. Piped, JSON,
batch, and stdin runs never prompt.

## Editors

Vim and Neovim can filter a buffer through the CLI:

```vim
:%!beesum-min --stdin --input text
:'<,'>!beesum-min --stdin --input text
```

There is also a small plugin in `contrib/vim/beesum.vim` with `:BeesumUrl`,
`:BeesumSelection`, and `:BeesumBuffer`. Copy it to `~/.vim/plugin/` or add
`contrib/vim` to `runtimepath`. Set `g:beesum_min_command` when the binary is
not `beesum-min`, and `g:beesum_min_arguments` for extra flags.

Emacs: `contrib/emacs/beesum.el` adds `beesum-min-url` and `beesum-min-region`,
with results in a `*beesum-min*` buffer.

## Scripts and agents

`--json` writes one object, `--jsonl` one compact object per batch item, and
progress stays on stderr. Exit codes: `0` success, `1` runtime failure, `2`
invalid arguments, `130` cancelled.

```bash
beesum-min "https://www.youtube.com/watch?v=..." --json | jq -r '.content'
beesum-min "..." --json | jq -e '.isSuccess' >/dev/null
cat transcript.vtt | beesum-min --stdin --input vtt --json > out.json
beesum-min --batch urls.txt --jsonl > results.jsonl
```

`content` is an empty string on failure, so check `isSuccess` before using it.
The fields are in [JSON output](json-output.md).

Do not paste the transcript into `--prompt-file`; it is sent separately as the
user message. Do not pass keys as arguments; they land in shell history and the
process list. Do not re-summarize `content` with another model.
