#!/usr/bin/env bash
# Cut the release page on the Gitea host (E1 acceptance: "the release page carries
# the artifacts and the checksums") — Gitea's REST API, no third-party CI actions:
# the host-agnostic way the repo releases until decision 3 (CI platform) lands.
#
# Needs a token with repo write access:
#   GITEA_TOKEN=<pat> scripts/create-release.sh v0.1.0
# The tag workflow (.github/workflows/release.yml) runs this when the repo has the
# GITEA_TOKEN secret set; without the secret it is skipped, and the release is cut
# by hand. The artifacts must exist first: scripts/publish-release.sh.
#
# Usage:
#   scripts/create-release.sh <tag>      e.g. v0.1.0
#
# The release description is the CHANGELOG delta for the tag (E4's script), so the
# page and the CHANGELOG can never disagree.
set -euo pipefail

cd "$(dirname "$0")/.."

tag="${1:?usage: create-release.sh <tag> (e.g. v0.1.0)}"
: "${GITEA_TOKEN:?set GITEA_TOKEN to a token with repo write access}"

host="${GITEA_HOST:-https://gitea.javabits.dedyn.io}"
repo="javabits/aircombat-battlesim"
version="${tag#v}"

# The release description: the CHANGELOG delta for this tag (E4's script).
notes="$(bash scripts/release-notes.sh "$tag")"

# Build the JSON payload with python3 — the notes carry quotes, newlines, and unicode.
payload="$(printf '%s' "$notes" | python3 -c '
import json, sys
print(json.dumps({
    "tag_name": sys.argv[1],
    "name": "AirCombat " + sys.argv[2],
    "body": sys.stdin.read(),
    "draft": False,
}))
' "$tag" "$version")"

release_id="$(curl -sf -X POST "$host/api/v1/repos/$repo/releases" \
    -H "Authorization: token $GITEA_TOKEN" \
    -H "Content-Type: application/json" \
    -d "$payload" | python3 -c 'import json, sys; print(json.load(sys.stdin)["id"])')"
echo "release created: id $release_id"

# Upload every artifact (the platform archives, the checksums, the tool package).
shopt -s nullglob
for f in artifacts/*; do
    [ -f "$f" ] || continue
    echo "uploading $(basename "$f")"
    curl -sf -X POST "$host/api/v1/repos/$repo/releases/$release_id/assets?file=$(basename "$f")" \
        -H "Authorization: token $GITEA_TOKEN" \
        -H "Content-Type: application/octet-stream" \
        --data-binary "@$f" > /dev/null
done

echo "done: $host/$repo/releases/tag/$tag"