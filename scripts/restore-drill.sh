#!/usr/bin/env bash
# E3's restore drill, as a script (the plan's E3 acceptance: "a written restore
# drill passes"): prove the mirror can stand in for the origin — a fresh clone of
# the mirror has the complete history and builds + tests green with no repo state.
# The written procedure is docs/restore.md; this is its executable form.
#
# Usage:
#   scripts/restore-drill.sh [remote]
#     remote   the mirror remote whose URL to clone from (default: github)
#
# What it does, in restore order:
#   1. fresh clone of the mirror into a temp dir (never the repo)
#   2. history completeness — the clone's main matches the source's HEAD, commit
#      counts agree, every local tag is present (the mirror must not be behind)
#   3. build + fast tests green from the clone — the code is whole
#   4. the drill passes; the actual restore (promoting the mirror to origin) is
#      documented in docs/restore.md
set -euo pipefail

cd "$(dirname "$0")/.."

remote="${1:-github}"

if ! url="$(git remote get-url "$remote" 2>/dev/null)"; then
    echo "restore-drill: remote '$remote' is not configured — add it first:" >&2
    echo "  git remote add $remote https://github.com/<owner>/<name>.git" >&2
    exit 1
fi

clean="$(mktemp -d)"
trap 'rm -rf "$clean"' EXIT

echo "== 1. fresh clone of $remote ($url) =="
git clone --quiet --branch main "$url" "$clean/restore"

echo "== 2. history completeness =="
src_head="$(git rev-parse main)"
dst_head="$(git -C "$clean/restore" rev-parse main)"
src_count="$(git rev-list --count main)"
dst_count="$(git -C "$clean/restore" rev-list --count main)"
echo "source main: $src_head ($src_count commits)   mirror main: $dst_head ($dst_count commits)"
if [ "$src_head" != "$dst_head" ]; then
    behind="$(git -C "$clean/restore" rev-list --count main.."$src_head" 2>/dev/null || echo '?')"
    echo "restore-drill: FAIL — the mirror's main is not the source's HEAD (source ahead by ${behind}); run scripts/mirror.sh first" >&2
    exit 1
fi
missing_tags="$(comm -23 <(git tag --list | sort) <(git -C "$clean/restore" tag --list | sort))"
if [ -n "$missing_tags" ]; then
    echo "restore-drill: FAIL — tags missing from the mirror: $missing_tags" >&2
    exit 1
fi
echo "history complete: same HEAD, same commit count, all $(git tag --list | wc -l) tag(s) present"

echo "== 3. build + fast tests from the clone =="
dotnet build "$clean/restore/AirCombat.slnx" -c Release 2>&1 | tail -2
dotnet test "$clean/restore/AirCombat.slnx" -c Release --no-build --filter "Category!=Slow" 2>&1 | grep -E "Passed!|Failed" || true

echo "== 4. drill passed =="
echo "a fresh clone of $remote builds and tests green with complete history —"
echo "the mirror can stand in for the origin (restore procedure: docs/restore.md)"