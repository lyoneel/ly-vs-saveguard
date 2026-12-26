#!/usr/bin/env bash
# Print the source modinfo version. Releases/ copies are ignored.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
mapfile -t infos < <(find "$ROOT" -mindepth 2 -maxdepth 2 -name modinfo.json -not -path "$ROOT/Releases/*" | sort)
if [ "${#infos[@]}" -ne 1 ]; then
  printf 'expected one source modinfo.json, found %s\n' "${#infos[@]}" >&2
  exit 1
fi

sed -n 's/.*"version": *"\([^"]*\)".*/\1/p' "${infos[0]}"
