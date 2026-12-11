#!/usr/bin/env bash
# E3 (decision 5: the mirror is GitHub): keep the off-site mirror in sync with the
# Gitea origin — main + all tags, to the mirror remote. This is the plan's named
# sync mechanism ("a scheduled push or a second remote"); run it after pushing to
# origin, or from a scheduler.
#
# Usage:
#   scripts/mirror.sh [remote]
#     remote   the mirror remote name (default: github)
#
# One-time setup (the mirror repo must exist on GitHub first):
#   git remote add github https://github.com/<owner>/<name>.git
#
# Auth: whatever the git credential helper provides (GCM on this host) — the script
# never sees a token.
set -euo pipefail

cd "$(dirname "$0")/.."

remote="${1:-github}"

if ! git remote get-url "$remote" >/dev/null 2>&1; then
    echo "mirror: remote '$remote' is not configured — add it first:" >&2
    echo "  git remote add $remote https://github.com/<owner>/<name>.git" >&2
    exit 1
fi

echo "== pushing main to $remote =="
git push "$remote" main

echo "== pushing tags to $remote =="
git push "$remote" --tags

# Report the mirrored state (the remote-tracking ref updates on push when present).
if git rev-parse -q --verify "refs/remotes/$remote/main" >/dev/null; then
    echo "mirror in sync: $remote/main = $(git rev-parse --short "$remote/main") (local main = $(git rev-parse --short main))"
else
    echo "mirror in sync: pushed main + tags to $remote"
fi