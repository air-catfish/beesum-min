# Security

The canonical policy is [SECURITY.md](https://github.com/air-catfish/beesum-min/blob/main/SECURITY.md).

## What runs where

`transcript-only` never sends the transcript to a model. Ollama talks to the
configured local endpoint. Cloud providers receive the transcript by design.

The MCP server is stdio by default. `--http` adds a listener on loopback, and a
token is required as soon as the bind is not loopback. Do not expose either to
an untrusted network.

API keys come from environment variables in the CLI and the MCP server.
`Beesum.Core` can also use the local secret store when no key provider is
supplied. Windows uses DPAPI; on Unix the file is `0600`, not encrypted.

`yt-dlp` runs as a child process with an argument list, never through a shell.
Tool URLs must be `http(s)`, and loopback, private, link-local, and cloud
metadata addresses are blocked unless `BEESUM_ALLOW_PRIVATE_URLS=1`. Docker runs
as UID/GID `10001` with pinned, checksummed `yt-dlp` and `deno`. There is no
telemetry and no background network activity.

## Known limits

- Unix secrets are permission-protected only.
- Packages are not signed and there is no SBOM.
- URL checks are syntactic; DNS is not resolved.
- No rate limit for a local caller.
- A prompt-injected transcript can make a summary misleading. It cannot execute
  code.
- Release tags are not signed.

## Reporting

Use GitHub Security Advisories, or the Codeberg tracker if GitHub is
unavailable. Do not open a public issue for an unfixed vulnerability.
