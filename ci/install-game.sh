#!/usr/bin/env bash
# Download and extract the official Vintage Story dedicated-server tarball.
# Prints the install directory on stdout. Logs go to stderr.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
VERSION="$(tr -d '[:space:]' < "$ROOT/ci/game-version")"
EXPECTED_SHA="$(tr -d '[:space:]' < "$ROOT/ci/game-sha256")"
CACHE_ROOT="${VS_CACHE_DIR:-${TMPDIR:-/tmp}/ly-vs-ci}"
DEST="$CACHE_ROOT/vintagestory-$VERSION"
TARBALL="$CACHE_ROOT/vs_server_linux-x64_${VERSION}.tar.gz"
URLS=(
  "https://cdn.vintagestory.at/gamefiles/stable/vs_server_linux-x64_${VERSION}.tar.gz"
  "https://account.vintagestory.at/files/stable/vs_server_linux-x64_${VERSION}.tar.gz"
)

log() {
  printf '%s\n' "$*" >&2
}

have_assemblies() {
  local dir="$1"
  test -f "$dir/VintagestoryAPI.dll" &&
    test -f "$dir/VintagestoryLib.dll" &&
    test -f "$dir/Lib/Newtonsoft.Json.dll" &&
    test -f "$dir/Lib/0Harmony.dll"
}

file_sha256() {
  sha256sum "$1" | awk '{print $1}'
}

if have_assemblies "$DEST"; then
  log "reusing Vintage Story $VERSION at $DEST"
  printf '%s\n' "$DEST"
  exit 0
fi

mkdir -p "$CACHE_ROOT"

if [ -f "$TARBALL" ] && [ "$(file_sha256 "$TARBALL")" != "$EXPECTED_SHA" ]; then
  log "cached tarball hash mismatch, downloading again"
  rm -f "$TARBALL"
fi

if [ ! -f "$TARBALL" ]; then
  downloaded=0
  for url in "${URLS[@]}"; do
    log "downloading $url"
    if curl --fail --location --silent --show-error --output "$TARBALL.part" "$url"; then
      mv "$TARBALL.part" "$TARBALL"
      downloaded=1
      break
    fi
    rm -f "$TARBALL.part"
  done
  if [ "$downloaded" -ne 1 ]; then
    log "could not download Vintage Story $VERSION server tarball"
    exit 1
  fi
fi

actual_sha="$(file_sha256 "$TARBALL")"
if [ "$actual_sha" != "$EXPECTED_SHA" ]; then
  log "tarball sha256 $actual_sha does not match $EXPECTED_SHA"
  exit 1
fi

rm -rf "$DEST"
mkdir -p "$DEST"
tar -xzf "$TARBALL" -C "$DEST"

if ! have_assemblies "$DEST"; then
  log "extracted tree at $DEST is missing game assemblies"
  exit 1
fi

log "installed Vintage Story $VERSION at $DEST"
printf '%s\n' "$DEST"
