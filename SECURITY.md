# Security

## Model

`beesum-min` is a local command-line tool. `beesum-mcp` is a local MCP server:
stdio by default, or a loopback HTTP listener when started with `--http`. Do not
expose either to an untrusted network; the HTTP transport deliberately has no TLS
and no user accounts.

## Secrets

API keys come from environment variables in the CLI and MCP server. The
`Beesum.Core` library can read the platform secret store when no key provider
callback is supplied. Windows uses DPAPI. Unix uses a user-only `0o600` file; it
is **not encrypted yet**, so the OS account is the boundary. Do not run it under
a shared account, and do not put keys in command-line arguments or committed
files.

## Data

With `transcript-only` (default) no transcript leaves the machine. With
`ollama`, it goes only to the configured local endpoint. Cloud providers receive
the transcript and prompt by design. Transcripts and history are written with
`0o600` files and `0o700` directories on Unix.

`yt-dlp` runs as a child process with an argument list, never through a shell.
Cookies, browser profiles, and proxies are opt-in.

## MCP

Tool URLs must be absolute `http(s)` URLs (any host yt-dlp supports). Embedded
credentials are rejected, and loopback, private, link-local and cloud-metadata
addresses are blocked by default; `BEESUM_ALLOW_PRIVATE_URLS=1` opts in. `file://`
and local paths are rejected. MCP tools do not write files. The agent still
controls the prompt, so treat model output as untrusted text: prompt injection in
a transcript can change what the summary says, but cannot execute commands
through beesum-min.

### HTTP transport

`beesum-mcp --http` listens on `127.0.0.1:8080` by default and is stateless. If a
bearer token is configured, it is compared in constant time; a non-loopback bind
(refused without a token) is the only supported way to reach it from another host,
and even then only behind TLS you terminate yourself. `Origin` is checked against
loopback when present, and `Host` is checked when the listener is loopback; a
non-loopback bind relies on the bearer token and your TLS proxy. Request bodies are capped at
1 MiB, requests time out after 10 minutes, and at most 16 requests run at once.
The transport has no TLS, no CORS and no rate limiting; it is meant for a local MCP
client.

## Hashes and signatures

Git commit hashes are integrity checks, not proof of authorship. Release assets
carry `SHA256SUMS`; Docker pins `yt-dlp` and `deno` and verifies their published
hashes. NuGet packages are not code-signed yet. API keys are not hashed: the
client must send the original key, so hashing at rest would make it unusable;
they are encrypted (Windows) or permission-protected (Unix) instead.

## Container

The image runs as UID/GID `10001`, not root. `yt-dlp` and `deno` are pinned and
verified with SHA-256 checksums; `.nupkg` files get a `SHA256SUMS` file. Base
images are pinned by digest, and GitHub Actions are pinned to commit SHAs.

## Known limitations

- Unix secrets are permission-protected, not encrypted.
- No package signing or SBOM yet; checksums only. NuGet packages are not signed.
- URL validation is syntactic: DNS resolution is not checked, so a public host name
  that resolves to a private address is not caught. Keep the MCP server local.
- The HTTP transport has no TLS and no rate limiting; put it behind a reverse proxy
  if you bind it beyond loopback, and use a long random token.
- No rate limiting; a local caller can submit a very large transcript.
- Prompt-injected summaries can be misleading; verify important claims.

## Reporting

Use **GitHub → Security → Advisories**. Include the version, a minimal
reproduction, and the impact. Do not open a public issue. Only the latest `0.x`
version is supported.
