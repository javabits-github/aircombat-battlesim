#!/usr/bin/env bash
# Release notes from the CHANGELOG (E4 — the plan's versioning unit): the CHANGELOG
# delta for a release tag — the lines added to CHANGELOG.md between the previous tag
# and the given tag.
#
# The CHANGELOG is a flat, newest-first bullet list with no version headings (a
# deliberate log-culture choice), so the git-native way to extract "what's new in this
# release" is the diff between tags, not a heading search.
#
# Usage:
#   scripts/release-notes.sh [tag]
#     tag   the tag to cut notes for (default: the most recent tag)
#
# Output: markdown on stdout (the release workflow writes it to the job summary).
# First release (no previous tag): the whole CHANGELOG body — from the first entry
# line, because the header above it is not release-note material.
set -euo pipefail

cd "$(dirname "$0")/.." # run from the repo root regardless of the caller's cwd

tag="${1:-}"
if [ -z "$tag" ]; then
    tag="$(git describe --tags --abbrev=0 2>/dev/null || true)"
    if [ -z "$tag" ]; then
        echo "release-notes: no tags in the repo — pass a tag, or cut one first" >&2
        exit 1
    fi
fi

if ! git rev-parse -q --verify "refs/tags/${tag}^{commit}" >/dev/null; then
    echo "release-notes: tag '${tag}' not found" >&2
    exit 1
fi

# The previous tag reachable from this one's first parent; empty = first release.
prev="$(git describe --tags --abbrev=0 "${tag}^" 2>/dev/null || true)"

if [ -n "$prev" ]; then
    # The delta: added CHANGELOG lines between the previous tag and this one, in file
    # order (newest first). The +++ file header is excluded; context lines (leading
    # space) and removed lines (leading -) are not additions. An added blank line is
    # just "+" and survives as a blank line.
    git diff "${prev}..${tag}" -- CHANGELOG.md | sed -n '/^+/ { /^+++/! s/^+//p }'
else
    # First release: everything from the first entry line on.
    git show "${tag}:CHANGELOG.md" | sed -n '/^- \[x\]/,$p'
fi