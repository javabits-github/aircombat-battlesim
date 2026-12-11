#!/usr/bin/env bash
# E1 release artifacts (decision 4: both release forms): per-platform self-contained
# single-file terminal binaries, their sha256 checksums, and the dotnet tool package.
# Every archive carries the simulation data beside the executable — LocateDataSubDir
# finds it there — so a downloaded binary runs the canonical battle on a machine with
# no .NET installed (the plan's E1 acceptance).
#
# Usage:
#   scripts/publish-release.sh [version]
#     version   the release version (default: the repo-wide <Version> in
#               Directory.Build.props — E4's single source, so the artifacts can
#               never drift from the build the tag workflow verifies)
#
# Output (artifacts/):
#   aircombat-<version>-<rid>.tar.gz    linux-x64, win-x64, osx-arm64, osx-x64
#   AirCombat.Terminal.<version>.nupkg  the dotnet tool (command: aircombat)
#   sha256sums.txt
#
# Format note: tar.gz everywhere (one tool, deterministic names; Windows 10+ ships
# bsdtar and Explorer extracts it, and 7-Zip/WinRAR open it too).
#
# Cross-platform note: every RID is published from the host — the .NET SDK
# cross-targets, so no per-OS runner is needed (the host's CI stays Linux-only
# until decision 3 lands).
set -euo pipefail

cd "$(dirname "$0")/.."

# --- version: the argument, else the repo-wide <Version> (the single source, E4) ---
version="${1:-}"
if [ -z "$version" ]; then
    version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props | head -1)"
fi
if [ -z "$version" ]; then
    echo "publish-release: no version given and Directory.Build.props has no <Version>" >&2
    exit 1
fi

out="artifacts"
rm -rf "$out"
mkdir -p "$out"

# --- the dotnet tool package (decision 4: both forms) ------------------------------
echo "== packing the dotnet tool =="
dotnet pack src/AirCombat.Terminal -c Release -o "$out"

# --- the per-platform self-contained single-file binaries ---------------------------
rids=(linux-x64 win-x64 osx-arm64 osx-x64)
for rid in "${rids[@]}"; do
    echo "== publishing $rid =="
    dotnet publish src/AirCombat.Terminal -c Release -r "$rid" --self-contained \
        -p:PublishSingleFile=true -o "$out/publish/$rid"
    # Stage: the executable + the simulation data beside it (LocateDataSubDir walks
    # up from the executable's directory and finds data/ there).
    stage="$out/stage/$rid"
    mkdir -p "$stage"
    if [ "$rid" = "win-x64" ]; then exe="AirCombat.Terminal.exe"; else exe="AirCombat.Terminal"; fi
    cp "$out/publish/$rid/$exe" "$stage/"
    cp -r data "$stage/data"
    tar -czf "$out/aircombat-$version-$rid.tar.gz" -C "$stage" .
done
rm -rf "$out/publish" "$out/stage"

# --- checksums ----------------------------------------------------------------------
echo "== checksums =="
(cd "$out" && sha256sum aircombat-"$version"-*.tar.gz "AirCombat.Terminal.$version.nupkg" > sha256sums.txt)
cat "$out/sha256sums.txt"

# --- acceptance (the plan's E1 criterion) -------------------------------------------
# The linux binary must run the canonical --non-interactive --ticks battle on a
# machine with no .NET on PATH — self-contained, data beside the exe. Extracted to
# a clean directory (never the repo), run with a stripped PATH.
echo "== acceptance: the linux-x64 binary, no .NET on PATH =="
clean="$(mktemp -d)"
trap 'rm -rf "$clean"' EXIT
tar -xzf "$out/aircombat-$version-linux-x64.tar.gz" -C "$clean"
summary="$(cd "$clean" && env PATH=/usr/bin:/bin ./AirCombat.Terminal --non-interactive --ticks 20000)"
echo "$summary" | tail -4
if ! echo "$summary" | grep -q "==="; then
    echo "publish-release: acceptance failed — the binary printed no battle summary" >&2
    exit 1
fi
echo "acceptance passed: the self-contained binary ran the 20000-tick battle"

echo "== artifacts =="
ls -lh "$out"