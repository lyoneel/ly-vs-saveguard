#!/usr/bin/env bash
# Upload the versioned zip to the GitLab generic package registry and create
# the matching GitLab release. Requires CI_COMMIT_TAG, CI_JOB_TOKEN, and the
# project API variables that GitLab CI already sets.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

: "${CI_COMMIT_TAG:?CI_COMMIT_TAG is required}"
: "${CI_JOB_TOKEN:?CI_JOB_TOKEN is required}"
: "${CI_API_V4_URL:?CI_API_V4_URL is required}"
: "${CI_PROJECT_ID:?CI_PROJECT_ID is required}"
: "${CI_PROJECT_NAME:?CI_PROJECT_NAME is required}"

ZIP="$("$ROOT/ci/check-tag.sh" "$CI_COMMIT_TAG")"
ZIP_NAME="$(basename "$ZIP")"
MODINFO="$(find "$ROOT" -mindepth 2 -maxdepth 2 -name modinfo.json -not -path "$ROOT/Releases/*" | sort)"
MOD_ID="$(sed -n 's/.*"modid": *"\([^"]*\)".*/\1/p' "$MODINFO")"
PACKAGE_URL="${CI_API_V4_URL}/projects/${CI_PROJECT_ID}/packages/generic/${MOD_ID}/${CI_COMMIT_TAG}/${ZIP_NAME}"

curl --fail --silent --show-error \
  --header "JOB-TOKEN: ${CI_JOB_TOKEN}" \
  --upload-file "$ZIP" \
  "$PACKAGE_URL"

NOTES="${CI_PROJECT_NAME} ${CI_COMMIT_TAG}. See CHANGELOG.md and docs/release-notes.md."

python3 - "$CI_COMMIT_TAG" "$ZIP_NAME" "$PACKAGE_URL" "$NOTES" <<'PY'
import json
import os
import sys
import urllib.error
import urllib.request

tag, zip_name, package_url, notes = sys.argv[1:]
body = {
    "tag_name": tag,
    "name": tag,
    "description": notes,
    "assets": {
        "links": [
            {
                "name": zip_name,
                "url": package_url,
                "link_type": "package",
            }
        ]
    },
}
request = urllib.request.Request(
    os.environ["CI_API_V4_URL"]
    + "/projects/"
    + os.environ["CI_PROJECT_ID"]
    + "/releases",
    data=json.dumps(body).encode(),
    headers={
        "JOB-TOKEN": os.environ["CI_JOB_TOKEN"],
        "Content-Type": "application/json",
    },
    method="POST",
)
try:
    with urllib.request.urlopen(request) as response:
        response.read()
except urllib.error.HTTPError as error:
    sys.stderr.write(error.read().decode() + "\n")
    raise SystemExit(1)
PY

printf 'published %s\n' "$CI_COMMIT_TAG"
