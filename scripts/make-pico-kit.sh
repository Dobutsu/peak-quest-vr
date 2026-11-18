#!/usr/bin/env bash
# A folder to hand to a Pico tester: the Pico APK, the Android level bundles and the scripts that install both
# (scripts/pico-kit: install.sh/.bat, get-logs.sh/.bat, bench.sh/.bat with bench-script.txt, README.txt). The levels are hard links when the kit is on the
# levels' own disk (13 GB otherwise copied).
#   scripts/make-pico-kit.sh <pico.apk>... [kit dir]   default kit dir: next to the levels, pico-kit/
#   scripts/make-pico-kit.sh <quest.apk> [kit dir]     a Quest APK (name not peak-pico*): the same kit with the
#                                                      Quest's README, default kit dir quest-kit/
# The kit's APKs are replaced by the ones given. Several Pico APKs: one -noasw (Pico 4) and one with SpaceWarp
# (Pico 4 Ultra); install.sh/.bat pick by the headset's GPU.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
[ $# -ge 1 ] || { echo "usage: scripts/make-pico-kit.sh <pico.apk>... [kit dir]" >&2; exit 1; }
apks=(); kit_arg=""
for a in "$@"; do
    case "$a" in
        *.apk) [ -f "$a" ] || { echo "no such APK: $a" >&2; exit 1; }; apks+=("$a") ;;
        *) kit_arg="$a" ;;
    esac
done
[ ${#apks[@]} -ge 1 ] || { echo "no APK given" >&2; exit 1; }
apk="${apks[0]}"
levels="$(cd "$root/work/levels-android" && pwd -P)"   # a symlink onto the external disk
ls "$levels"/*.assetBundle >/dev/null 2>&1 || { echo "no level bundles in $levels (disk not mounted?)" >&2; exit 1; }
device=pico; readme=README.txt
case "$(basename "$apk")" in peak-pico*) ;; *) device=quest; readme=README-quest.txt ;; esac
kit="${kit_arg:-$(dirname "$levels")/$device-kit}"

mkdir -p "$kit/maps"
rm -f "$kit"/*.apk
cp "${apks[@]}" "$kit/"
for f in "$levels"/*.assetBundle; do
    dst="$kit/maps/$(basename "$f")"
    [ "$dst" -ef "$f" ] && continue
    rm -f "$dst"
    ln "$f" "$dst" 2>/dev/null || cp "$f" "$dst"
done
for f in install.sh get-logs.sh bench.sh; do cp "$root/scripts/pico-kit/$f" "$kit/" && chmod +x "$kit/$f"; done
# the game reads the bench script line by line: LF as it is, a CR would end up in its commands
cp "$root/scripts/pico-kit/bench-script.txt" "$kit/"
# Windows' cmd wants CRLF in .bat files (labels and goto break on LF), and Notepad in the README
for f in install.bat get-logs.bat bench.bat; do sed 's/$/\r/' "$root/scripts/pico-kit/$f" > "$kit/$f"; done
sed 's/$/\r/' "$root/scripts/pico-kit/$readme" > "$kit/README.txt"
du -sh "$kit"
ls -la "$kit" "$kit/maps"
