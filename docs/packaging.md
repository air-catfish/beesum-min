# Packages

Four packages are produced by `scripts/pack.sh`:

| Package | Kind | Contents |
| --- | --- | --- |
| `beesum-min` | .NET tool | the CLI |
| `beesum-mcp` | .NET tool | the MCP server (stdio and HTTP) |
| `Beesum.Core` | library | the embedding surface: pipeline, WebVTT parser, yt-dlp integration, LLM providers, DI |
| `Beesum.Testing` | library | in-memory doubles and `AddBeesumTesting()` for tests |

All four share the version from `Directory.Build.props` and are published
together to nuget.org and GitHub Packages. Symbol packages (`.snupkg`) are
produced too, and `SHA256SUMS` is written next to them.

The policy: the tools are the user-facing products; the libraries are the
supported embedding story. `Beesum.Core` and `Beesum.Testing` are not internal
implementation details — they are versioned, documented, and published so
`dotnet add package Beesum.Core` works. `Beesum.Testing` is test-only
infrastructure and has no place in a production dependency graph.

## Build packages locally

```bash
bash scripts/pack.sh
```

## Install

Tools:

```powershell
dotnet tool install -g beesum-min
dotnet tool install -g beesum-mcp
```

Libraries:

```powershell
dotnet add package Beesum.Core
dotnet add package Beesum.Testing   # test projects
```

The tool packages do not depend on the libraries being installed separately;
the CLI and MCP server carry their own copy of Core.

## nuget.org: Trusted Publishing

No long-lived `NUGET_API_KEY` is stored. The `NuGet` workflow uses GitHub OIDC via
`NuGet/login@v1`; the token lives for one job, and it pushes every `.nupkg` in
`artifacts/packages` (tools and libraries).

One-time setup:

1. **nuget.org → Account → Trusted Publishing → Add policy**
   - Repository owner: `air-catfish`
   - Repository: `beesum-min`
   - Workflow file: `nuget.yml` (the filename, not the workflow display name)
   - Environment: `release`
2. **GitHub → Settings → Environments → New environment → `release`**
   - Add an **environment secret**: `NUGET_USER` = your nuget.org profile name,
     not your email.
   - Optional: required reviewers as a publish gate.
3. Push a `v*` tag, or run **Actions → NuGet → Run workflow** with an existing tag
   (for example `v0.4.0`).

The policy is permanent for a public repository after the first successful
publish; private repositories have a seven-day temporary window.

## GitHub Packages

The release workflow publishes the same four packages to GitHub Packages with
`GITHUB_TOKEN`. That source requires authentication for consumers, even when the
packages are public:

```powershell
dotnet nuget add source "https://nuget.pkg.github.com/air-catfish/index.json" `
  --name github --username air-catfish --password "<PAT with read:packages>"
```

Then install with `--add-source github`, or put it in `nuget.config`.

## Release checklist

1. Set the version in `Directory.Build.props` (currently `0.5.0`) and the same
   version in `src/Beesum.Mcp/.mcp/server.json`; `scripts/pack.sh` fails if they
   differ.
2. Move the `[Unreleased]` entries in `CHANGELOG.md` under the new version and
   add `docs/release-notes/vX.Y.Z.md` (the release workflow reads it).
3. Create the trusted publishing policy and the `release` environment secret
   `NUGET_USER` (once).
4. Create a signed tag and push it:

   ```bash
   git tag -s v0.5.0 -m "beesum-min 0.5.0"
   git verify-tag v0.5.0
   git push origin v0.5.0
   ```

   If you do not have a signing key, create an unsigned tag and enable immutable
   releases in the repository settings; it is weaker.

5. The tag runs two workflows: `Release` (GitHub Packages, Docker images, GitHub
   release with all packages and `SHA256SUMS`) and `NuGet` (nuget.org with
   symbols). For an already existing tag, dispatch `NuGet` manually.

## Verify a local pack

```bash
unzip -l artifacts/packages/Beesum.Core.*.nupkg | grep -E "lib/net10.0/Beesum.Core.dll|README.md"
unzip -l artifacts/packages/Beesum.Testing.*.nupkg | grep -E "lib/net10.0/Beesum.Testing.dll|README.md"
```

CI's pack job fails if either library package is missing, and the tool-install
smoke test still installs `beesum-min` and `beesum-mcp` from the same folder.
