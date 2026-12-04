# Contributing

## Build and test

```bash
dotnet build beesum-min.slnx -p:NuGetAudit=false -m:1 -nodeReuse:false
dotnet run --project tests/Beesum.Core.Tests
dotnet run --project tests/Beesum.Mcp.Tests
dotnet run --project tests/Beesum.Min.Cli.Tests
dotnet run --project tests/Beesum.Testing.Tests
dotnet run --project tests/Beesum.Samples.Tests
```

`dotnet test beesum-min.slnx` also works with the Microsoft.Testing.Platform
runner configured in `global.json`. The fallback in
`docs/troubleshooting/vstest-low-integrity.md` is for a specific Windows
environment issue, not the normal path.

The build treats warnings as errors. Keep it at **0 warnings**, and run the
formatter before opening a PR:

```bash
dotnet format beesum-min.slnx --verify-no-changes --no-restore
```

## Coverage

CI collects coverage and enforces a floor:

```bash
bash scripts/coverage.sh
```

It requires `dotnet-coverage` and `python3` (the script installs the tool on
first use). The floor is intentionally below the current number, not a target
to game.

## Changes

- Prefer small, behavior-preserving changes with a regression test.
- Do not add a dependency without a concrete use and a note in the PR.
- `main` is protected. Work on a branch and open a pull request.
- Update `CHANGELOG.md` for user-visible changes; update `HANDOFF.md` when the
  project state or release process changes.
- The audit baseline and the remaining cleanup plan are in
  [`docs/quality-audit.md`](docs/quality-audit.md).

## Code style

The rules are in `.editorconfig` (LF line endings, 4 spaces for C#, 2 for
JSON/YAML/XML, system usings first). Public API in `Beesum.Core` and
`Beesum.Testing` must have XML docs; the compiler enforces it.

## Security

Report vulnerabilities through GitHub Security Advisories, not public issues.
See [`SECURITY.md`](SECURITY.md).
