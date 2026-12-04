#!/usr/bin/env bash
# Collects coverage for the production assemblies and enforces a floor.
# Usage: bash scripts/coverage.sh (after a Release build).
set -euo pipefail

coverage_version="${DOTNET_COVERAGE_VERSION:-18.12.0}"
floor="${COVERAGE_FLOOR:-70}"

if ! command -v dotnet-coverage >/dev/null 2>&1; then
  dotnet tool install --global dotnet-coverage --version "$coverage_version"
fi
export PATH="$PATH:$HOME/.dotnet/tools"

out="artifacts/coverage"
rm -rf "$out"
mkdir -p "$out"

projects=(
  Beesum.Core.Tests
  Beesum.Mcp.Tests
  Beesum.Min.Cli.Tests
  Beesum.Testing.Tests
  Beesum.Samples.Tests
)

for project in "${projects[@]}"; do
  dotnet-coverage collect -f cobertura -o "$out/$project.xml" \
    "dotnet run --project tests/$project -c Release --no-build"
done

dotnet-coverage merge "$out"/*.Tests.xml -f cobertura -o "$out/merged.xml"

python_bin="${PYTHON:-python3}"
"$python_bin" - "$out/merged.xml" "$floor" <<'PY'
import sys
import xml.etree.ElementTree as ET

merged, floor = sys.argv[1], float(sys.argv[2])
production = {"Beesum.Core", "beesum-mcp", "beesum-min", "Beesum.Testing", "01-quick-start"}

total = covered = 0
for package in ET.parse(merged).getroot().findall(".//package"):
    if package.get("name") not in production:
        continue
    for cls in package.findall("./classes/class"):
        for line in cls.findall("./lines/line"):
            total += 1
            if int(line.get("hits", "0")) > 0:
                covered += 1

percent = 100.0 * covered / total if total else 0.0
print(f"production line coverage: {covered}/{total} = {percent:.2f}% (floor {floor:.0f}%)")
sys.exit(0 if percent >= floor else 1)
PY
