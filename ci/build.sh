#!/usr/bin/env bash
# Shared CI entry: ensure a Vintage Story install, then test and build the zip.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

have_assemblies() {
  local dir="$1"
  test -n "$dir" &&
    test -f "$dir/VintagestoryAPI.dll" &&
    test -f "$dir/VintagestoryLib.dll" &&
    test -f "$dir/Lib/Newtonsoft.Json.dll" &&
    test -f "$dir/Lib/0Harmony.dll"
}

if ! have_assemblies "${VINTAGE_STORY:-}"; then
  VINTAGE_STORY="$("$ROOT/ci/install-game.sh")"
  export VINTAGE_STORY
fi

printf 'VINTAGE_STORY=%s\n' "$VINTAGE_STORY"
dotnet --version
make test
make build

shopt -s nullglob
zips=(Releases/*.zip)
if [ "${#zips[@]}" -ne 1 ]; then
  printf 'expected one release zip, found %s\n' "${#zips[@]}" >&2
  exit 1
fi

printf 'built %s\n' "${zips[0]}"
