# JSON output

`--json` writes one object to stdout instead of text. Progress stays on stderr,
so stdout is always parseable.

```powershell
beesum-min "https://www.youtube.com/watch?v=..." --json -o result.json
```

Exit codes do not change: `0` success, `1` runtime failure (the object has
`"isSuccess": false`), `2` invalid arguments (no JSON at all), `130` cancelled.

```json
{
  "isSuccess": true,
  "content": "Summary text",
  "providerId": "ollama",
  "errorMessage": null,
  "modelName": "llama3.2",
  "usage": { "promptTokens": 120, "completionTokens": 80, "totalTokens": 200 },
  "durationMs": 842.5,
  "stats": {
    "rawCharacters": 4266,
    "rawLines": 61,
    "cleanCharacters": 529,
    "cleanLines": 12,
    "savedPercent": 87.6,
    "estimatedRawTokens": 1422,
    "estimatedCleanTokens": 177
  },
  "language": "en"
}
```

| Field | Notes |
| --- | --- |
| `isSuccess` | `false` for expected failures |
| `content` | Text, empty on failure |
| `providerId` | `null` if the pipeline failed before calling a provider |
| `errorMessage` | Reason on failure, `null` on success |
| `modelName` | `null` when the provider does not report one |
| `usage` | Token counts, or `null` |
| `durationMs` | Time in the provider call, or `null` on failure |
| `stats` | Raw versus cleaned sizes, `null` for stdin text |
| `language` | Subtitle tag that was used, when known |

Every field is always present; unknown data is `null`. `stats` covers the whole
subtitle file, not a `--from` / `--to` clip. The shape is additive inside `0.x`:
new optional fields can appear, existing names and types stay.

A failure looks like this:

```json
{
  "isSuccess": false,
  "content": "",
  "providerId": "ollama",
  "errorMessage": "model 'llama3.2' not pulled",
  "modelName": "llama3.2",
  "usage": null,
  "durationMs": null,
  "stats": null,
  "language": null
}
```

`stats` fields: `rawCharacters` and `rawLines` describe the downloaded subtitle
document, `cleanCharacters` and `cleanLines` the text that goes to the model,
`savedPercent` is the share removed (0 to 100, one decimal), and the token
fields use `(chars + 2) / 3`.

## Batch

`--batch` writes an array, `--jsonl` one object per line. Batch objects carry
`url` as the first field and are otherwise identical:

```json
[
  {
    "url": "https://www.youtube.com/watch?v=abc",
    "isSuccess": true,
    "content": "Summary text",
    "providerId": "ollama",
    "errorMessage": null,
    "modelName": "llama3.2",
    "usage": null,
    "durationMs": 12.4,
    "stats": null,
    "language": null
  }
]
```

Single-URL output has no `url` field. The same data is available through
`SummaryResult` in [the library](embedding.md).
