#!/usr/bin/env bash
# Pulls the game's own log files from the headset (unity-tools/Runtime/QuestLogFile.cs: one per launch, the last 10
# kept) into work/logs/quest/ and prints the newest one's path. Works while the game runs (the file is flushed every
# second) and after it is closed. Reading only: no headset lock needed.
#   scripts/quest-logs.sh            -> pulls all, prints the newest
#   scripts/quest-logs.sh --summary  -> also: the [start] line, the scenes, the errors and the [stats] of the newest
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
adb="/Applications/Unity/Hub/Editor/6000.3.15f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
remote="/sdcard/Android/data/io.peakvr.quest/files/logs"
local="$root/work/logs/quest"

"$adb" get-state >/dev/null 2>&1 || { echo "no headset connected" >&2; exit 1; }
files="$("$adb" shell "ls $remote 2>/dev/null" | tr -d '\r' | grep '^game-.*\.log$' || true)"
[ -n "$files" ] || { echo "no log files on the headset (a build without QuestLogFile?)" >&2; exit 1; }
mkdir -p "$local"
for f in $files; do "$adb" pull "$remote/$f" "$local/$f" >/dev/null; done
newest="$local/$(echo "$files" | sort | tail -1)"
echo "$newest"

if [ "${1:-}" = "--summary" ]; then
    echo "--- $(wc -l < "$newest" | tr -d ' ') lines"
    grep -E '^[^ ]+ +\+ *[0-9]+ (\[start\]|\[scene\] loaded|\[quit\]|\[focus\]|\[pause\])' "$newest" || true
    echo "--- errors and exceptions (first line, most frequent first)"
    grep -E '^[^ ]+ +\+ *[0-9]+ [EXA] ' "$newest" | sed -E 's/^[^ ]+ +\+ *[0-9]+ //' | sort | uniq -c | sort -rn | head -20 || true
    echo "--- repeats"
    grep -F '[repeats]' "$newest" | sed -E 's/^[^ ]+ +\+ *[0-9]+ \[repeats\] \+([0-9]+) x /\1 /' \
        | awk '{n=$1; $1=""; s[$0]+=n} END {for (k in s) print s[k] k}' | sort -rn | head -10 || true
    echo "--- stats"
    grep -F '[stats]' "$newest" || true
fi
