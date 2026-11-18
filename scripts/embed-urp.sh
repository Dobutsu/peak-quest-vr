#!/usr/bin/env bash
# URP embedded in work/project (Packages/com.unity.render-pipelines.universal, Unity takes it over the registry's) with
# patches/urp/*.patch applied: the hooks the port needs inside URP itself.
#   0001-directional-slice-override  ShadowUtils.directionalSliceOverride: the main light's cascade fit replaced
#                                    after the engine's (QuestShadowAnchor: shadows around the player, not ahead of
#                                    the view; the trees' shadows jumped as the head turned, 17.11)
# Run by sync-project.sh and make-project.sh. Idempotent: the package copied once (Library/PackageCache ->
# work/urp-pristine -> Packages/), the patched files rebuilt from the pristine ones and copied when they differ.
#   scripts/embed-urp.sh
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
project="$root/work/project"
embedded="$project/Packages/com.unity.render-pipelines.universal"

# The package as it came (work/urp-pristine): Unity drops its cache copy once the embedded one takes over
pristine="$root/work/urp-pristine"
if [ ! -d "$pristine" ]; then
    cached="$(ls -d "$project"/Library/PackageCache/com.unity.render-pipelines.universal@* 2>/dev/null | head -1)"
    [ -n "$cached" ] || { echo "no URP in Library/PackageCache nor work/urp-pristine: open the project once (make-project.sh)" >&2; exit 1; }
    version="$(sed -n 's/.*"version": "\([^"]*\)".*/\1/p' "$cached/package.json" | head -1)"
    want="$(sed -n 's/.*"com.unity.render-pipelines.universal": "\([^"]*\)".*/\1/p' "$project/Packages/manifest.json")"
    [ "$version" = "$want" ] || { echo "URP in the cache is $version, the manifest wants $want" >&2; exit 1; }
    cp -R "$cached" "$pristine"
    chmod -R u+w "$pristine"
fi
if [ ! -d "$embedded" ]; then
    cp -R "$pristine" "$embedded"
    echo "URP embedded"
fi

# The patched files rebuilt from the cache's originals each run, copied over only when they differ (Unity reimports
# by modification time): a changed patch replaces its older version
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
files="$(sed -n 's|^+++ b/\([^[:space:]]*\).*|\1|p' "$root"/patches/urp/*.patch | sort -u)"
for f in $files; do
    mkdir -p "$work/$(dirname "$f")"
    cp "$pristine/$f" "$work/$f" 2>/dev/null || : > "$work/$f"
    chmod u+w "$work/$f"
done
for patch in "$root"/patches/urp/*.patch; do
    patch -p1 --forward --batch --silent -d "$work" < "$patch" || { echo "URP patch failed: $(basename "$patch")" >&2; exit 1; }
done
for f in $files; do
    if ! cmp -s "$work/$f" "$embedded/$f"; then
        cp "$work/$f" "$embedded/$f"
        echo "URP: $f patched"
    fi
done
