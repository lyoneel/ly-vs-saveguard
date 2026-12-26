#!/usr/bin/env bash
# Require CI_COMMIT_TAG or GITHUB_REF_NAME to be v plus the modinfo version,
# and require the matching versioned zip.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

TAG="${1:-${CI_COMMIT_TAG:-${GITHUB_REF_NAME:-}}}"
VERSION="$("$ROOT/ci/mod-version.sh")"
EXPECTED="v${VERSION}"

if [ -z "$TAG" ]; then
  printf 'no tag given\n' >&2
  exit 1
fi

if [ "$TAG" != "$EXPECTED" ]; then
  printf 'tag %s does not match modinfo version %s\n' "$TAG" "$VERSION" >&2
  exit 1
fi

shopt -s nullglob
zips=(Releases/*.zip)
if [ "${#zips[@]}" -ne 1 ]; then
  printf 'expected one release zip, found %s\n' "${#zips[@]}" >&2
  exit 1
fi

MODINFO="$(find "$ROOT" -mindepth 2 -maxdepth 2 -name modinfo.json -not -path "$ROOT/Releases/*" | sort)"
MOD_ID="$(sed -n 's/.*"modid": *"\([^"]*\)".*/\1/p' "$MODINFO")"
EXPECTED_ZIP="Releases/${MOD_ID}_${VERSION}.zip"
if [ "${zips[0]}" != "$EXPECTED_ZIP" ]; then
  printf 'zip %s does not match %s\n' "${zips[0]}" "$EXPECTED_ZIP" >&2
  exit 1
fi

printf '%s\n' "$EXPECTED_ZIP"
