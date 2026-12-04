# Versioning

The project follows [Semantic Versioning 2.0.0](https://semver.org/).

## Before 1.0

`0.x` is explicitly unstable: a minor bump (`0.1` → `0.2`) may contain breaking
changes to the public API. Patch releases (`0.1.1`) are bug fixes only.

Pin an exact package version if you embed `Beesum.Core` before 1.0:

```xml
<PackageReference Include="Beesum.Core" Version="0.5.0" />
```

## After 1.0

- Breaking changes only in a major version.
- A public API is deprecated for at least one minor release before removal.
- Deprecations use `[Obsolete]` with a migration hint.

## Packages

The `beesum-min` and `beesum-mcp` tools and the `Beesum.Core` and
`Beesum.Testing` libraries are versioned together from `Directory.Build.props`
and published from the same tag. Embedders can pin an exact version when they
need one; the tools keep their normal `dotnet tool install -g` upgrade path.

Pre-release versions use a suffix (`0.2.0-rc.1`) and are not picked up by default
by NuGet ranges.

## Support

Only the latest minor of the current major gets security fixes. There are no
maintained LTS branches before 1.0.

## Dependencies

The runtime target is .NET 10 (LTS), and the `Microsoft.Extensions.*` and
`System.Security.Cryptography.*` packages, the Docker base images and the CI SDK
follow that major. Dependabot keeps minor and patch updates enabled, but major
bumps are applied deliberately together with a runtime upgrade (see
`Directory.Build.props` and `global.json`), so `.github/dependabot.yml` ignores
`version-update:semver-major` for those packages and images.

## Release cadence

No fixed schedule. Patches when needed, minors when a feature set is coherent and
tested. Release notes live in `docs/release-notes/`.
