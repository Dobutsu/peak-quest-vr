#!/usr/bin/env bash
# The level test (scripts/views/level-sweep.txt) on a list of levels, with no one in the headset: one launch of the
# game per level, the run in work/views/<prefix>-L<n>. Levels whose run already has a bench.tsv are skipped, so a
# stopped sweep goes on where it was. The headset is taken under quest-lock and put to sleep at the end; between
# levels it sleeps while its battery is hotter than --cool degrees (40).
#   scripts/level-sweep.sh [--apk <apk>] [--prefix <name>] [--script <template>] [--cool <C>] <level> [<level> ...]
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
adb="/Applications/Unity/Hub/Editor/6000.3.15f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
files="/sdcard/Android/data/io.peakvr.quest/files"
apk=""; prefix="sweep"; template="$root/scripts/views/level-sweep.txt"; cool=40; levels=()
while [ $# -gt 0 ]; do
    case "$1" in
        --apk) apk="$2"; shift ;;
        --prefix) prefix="$2"; shift ;;
        --script) template="$2"; shift ;;
        --cool) cool="$2"; shift ;;
        *) levels+=("$1") ;;
    esac
    shift
done
[ ${#levels[@]} -gt 0 ] || { sed -n 2,7p "$0"; exit 1; }

"$root/scripts/quest-lock.sh" acquire "level-sweep $prefix"
done_with_headset() {
    "$root/scripts/quest-off.sh" || true
    "$root/scripts/quest-lock.sh" release || true
}
trap done_with_headset EXIT
"$adb" start-server >/dev/null 2>&1 || true
if [ -n "$apk" ]; then
    "$adb" shell input keyevent KEYCODE_WAKEUP
    "$adb" install -r -g "$apk" | tail -1
fi
battery() { "$adb" shell dumpsys battery | awk -v k="$1" '$1 == k":" { print $2 }' | tr -d '\r'; }
# a headset gone from USB (taken off the cable, rebooted) ends the sweep with what it has
headset_here() { "$adb" get-state >/dev/null 2>&1 || { echo "== the headset is gone from adb: the sweep stops here"; exit 1; }; }

for level in "${levels[@]}"; do
    name="$prefix-L$level"
    [ -f "$root/work/views/$name/bench.tsv" ] && { echo "== Level_$level: done already"; continue; }
    # keep the lock fresh: an owner file older than 30 minutes counts as stale
    touch "$HOME/.quest-headset.lock/owner" 2>/dev/null || true
    headset_here
    temp=$(( $(battery temperature) / 10 )); charge="$(battery level)"
    while [ "$temp" -gt "$cool" ] || [ "$charge" -lt 25 ]; do
        echo "== battery $temp C, $charge %: the headset sleeps 5 minutes"
        "$root/scripts/quest-off.sh" >/dev/null 2>&1 || true
        sleep 300
        touch "$HOME/.quest-headset.lock/owner" 2>/dev/null || true
        headset_here
        temp=$(( $(battery temperature) / 10 )); charge="$(battery level)"
    done
    echo "== Level_$level ($(date +%H:%M), battery $temp C, $charge %)"
    script="$root/work/views/$name.script.txt"
    mkdir -p "$root/work/views"
    sed "s/{level}/$level/g" "$template" > "$script"
    "$adb" shell "rm -f $files/views-request $files/views-request.tmp"
    if ! "$root/scripts/quest-test.sh" 45 >/dev/null; then
        echo "launch without XR, again"
        "$root/scripts/quest-test.sh" 45 >/dev/null || { echo "Level_$level: no launch" >&2; continue; }
    fi
    # a game that died (out of memory) leaves the run without its end: on to the next level
    python3 "$root/scripts/peak_views.py" quest "$script" --name "$name" --timeout 25 \
        || echo "Level_$level: the run did not finish" >&2
    "$adb" shell am force-stop io.peakvr.quest || true
done
